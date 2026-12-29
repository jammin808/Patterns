// Bitfocus Companion module for Patterns — the desk's wire (one line per press, STATE pushed on
// every change) as Companion 5 keys: actions, feedbacks in the palette's colours, variables that
// label the banks, presets in sections, and the desk found on the network by itself. Round 74:
// every line sent is matched to its reply (the wire answers every line, in order), so a key can
// ask the desk a question — NAV, MENU PAGE Looks, MENU LOOK Walk-in — and the Navigator lays the
// answer on the slot keys; the desk's actions come back as ACTION lines while Companion records
// a button; a key can learn its line from what the desk does next.
import { createHmac } from 'node:crypto'
import { InstanceBase, InstanceStatus, TCPHelper } from '@companion-module/base'
import { buildActions } from './actions.js'
import { buildFeedbacks } from './feedbacks.js'
import { buildNavPresets, buildPresets, buildShowPresets, structure } from './presets.js'
import { variableDefinitions } from './variables.js'
import { configFields, connectionTarget, groupEnabled, groupOf } from './config.js'
import { emptyState, showSignature, upcoming, variableValues } from './state.js'
import { KNOWN_PROTOCOL, Navigator, payload } from './nav.js'

/** The module's own version, said on HELLO so the desk's Remote page can show which module a deck runs. */
export const MODULE_VERSION = '3.28.0'

/** Round 87: how long a token-holding connection waits for the desk's NONCE before it asks the desk for one. */
export const NONCE_WAIT_MS = 1500

/** Round 89: the only nonce the module proves — 32 lowercase hex, as a desk makes it (16 random bytes). */
export const NONCE_SHAPE = /^[0-9a-f]{32}$/

/** Round 89: what the connection says when it keeps the token: the desk is another machine's and asks for no proof. */
export const NO_PROOF_WORDS = 'The desk asks for no proof — update Patterns; the token stays here'

/**
 * Round 91 (ADR-016): what the connection says when the desk wants the token and the config has none — a desk with a
 * token shows its state only to a paired connection, so this one reads no STATE and runs no verb until the token is typed.
 */
export const NEEDS_TOKEN_WORDS = 'Pairing token needed — this desk asks for its pairing token and shows its state only to a paired connection: type it into this connection (Remote page, TRUST, on the desk)'

/** Round 91: what the connection says when it holds a token and the desk refuses it as unpaired — NEW TOKEN on the desk since it was typed. */
export const TOKEN_NOT_TAKEN_WORDS = "The desk did not take this connection's token — NEW TOKEN on the desk? Type its token again (Remote page, TRUST, on the desk)"

/** How long a question to the desk waits for its answer before the key gives up. */
export const ASK_TIMEOUT_MS = 5000

/** What the state carries that a feedback reads: every boolean feedback is rechecked on every STATE. */
class PatternsInstance extends InstanceBase {
	constructor(internal) {
		super(internal)
		this.socket = null
		this.state = emptyState()
		this.buffer = ''
		this.standbyId = '' // the standby id this instance last saw — every cue_go sends it
		this.showSignature = '' // the show's lists as last turned into presets — rebuilt only when they change
		this.fixed = null // the fixed presets, built once
		this.navInfo = null // the reply to NAV: the rails and the pages, for the Navigator's own presets
		this.pending = [] // round 74: one entry per line sent, in order — a resolver for a question, null for a press
		this.recording = false // round 74: Companion's Action Recorder is open on a button of this connection
		this.lastAction = '' // round 74: the last ACTION line the desk fed
		this.actionWaiters = [] // round 74: a key learning its line waits here for the next ACTION
		/** How the wire is opened — a test hands in a fake; the desk gets a TCPHelper. */
		this.socketFactory = (host, port) => new TCPHelper(host, port)
		this.nonceWaitMs = NONCE_WAIT_MS // round 87: the tests shorten it
		this.authTimer = null // round 87: the wait for the desk's NONCE; round 89: when it ends the module asks for one
		this.authed = false // round 87: AUTH or AUTH-PROOF has been sent on this connection
		this.settled = false // round 91: the pairing is settled — paired, open, refused, or nothing more to prove — and the recorder re-armed
		this.paired = false // round 91: the desk answered this connection's proof OK (paired, or open) — only then is "not paired" a token no longer taken
		this.readsAsked = false // round 91: NAV asked on this connection — at the pairing's end, or at a greeting that came before any NONCE
		this.proofRefused = false // round 91: the desk answered this connection's proof "wrong token" — its next NONCE is not proved again
		this.connection = 0 // round 91: moves with every connection, so an answer to an older one's proof settles nothing on this one
		this.askTimeoutMs = ASK_TIMEOUT_MS // round 91: the tests shorten it
		this.heardNonce = false // round 89: a NONCE, or an OK to the module's NONCE ask, came on this connection — plain AUTH never follows one
		this.nav = new Navigator({
			ask: (line) => this.ask(line),
			say: (line) => this.send(line),
			log: (level, text) => this.log(level, text),
			changed: (nav) => this.onNavChanged(nav),
		})
		this.nav.onProtocol = (version) => this.onProtocol(version)
	}

	/**
	 * Round 80: the desk's descriptor version, read from its NAV and MENU replies. A newer desk is said on the
	 * connection (a warning, not a fault: the keys keep working on what this module understands) and in
	 * `desk_protocol`; the same or an older version is a fact in the variable alone.
	 */
	onProtocol(version) {
		this.setVariableValues({ desk_protocol: String(version) })
		if (version > KNOWN_PROTOCOL) {
			this.log('warn', `The desk speaks descriptor protocol ${version}; this module knows ${KNOWN_PROTOCOL} — update the module for what is new`)
			this.updateStatus(InstanceStatus.UnknownWarning, `Desk protocol ${version}, this module knows ${KNOWN_PROTOCOL} — update the module`)
		}
	}

	async init(config) {
		this.config = config
		this.updateStatus(InstanceStatus.Connecting)
		this.ctx = {
			send: (line) => this.send(line),
			ask: (line) => this.ask(line),
			log: (level, text) => this.log(level, text),
			state: () => this.state,
			standbyId: () => this.standbyId,
			upcoming: () => upcoming(this.state),
			nav: () => this.nav,
			recording: () => this.recording,
			nextAction: (signal) => this.nextAction(signal),
		}
		this.defineKeys()
		this.setVariableDefinitions(variableDefinitions())
		this.setVariableValues({ ...variableValues(this.state), ...this.nav.variables() })
		this.refreshPresets()
		this.initSocket()
	}

	/** The actions and the feedbacks: some offer the show's own titles as choices. */
	defineKeys() {
		this.setActionDefinitions(buildActions(this.ctx))
		this.setFeedbackDefinitions(buildFeedbacks(this.ctx))
	}

	async destroy() {
		if (this.socket) {
			this.socket.destroy()
			this.socket = null
		}
		this.dropPending('the connection closed')
	}

	async configUpdated(config) {
		this.config = config
		this.initSocket()
		this.refreshPresets() // the ticked groups may have changed
	}

	getConfigFields() {
		return configFields()
	}

	// ---- presets: the fixed ones, the show's own and the Navigator's, through the ticked groups --------------

	/** The fixed presets, the show's own and the Navigator's rails and pages, in their sections, through the ticked groups. */
	refreshPresets() {
		this.fixed ??= buildPresets()
		const show = buildShowPresets(this.state)
		const nav = buildNavPresets(this.navInfo)
		const presets = { ...this.fixed.presets, ...show.presets, ...nav.presets }
		const categories = { ...this.fixed.categories, ...show.categories, ...nav.categories }
		const sections = structure(categories, (category) => groupEnabled(this.config, groupOf(category)))
		const kept = {}
		for (const section of sections) for (const id of section.definitions) kept[id] = presets[id]
		this.setPresetDefinitions(sections, kept)
	}

	/** The choices and the presets built from the show itself, rebuilt when the lists change. */
	refreshShowLists() {
		const signature = showSignature(this.state)
		if (signature === this.showSignature) return
		this.showSignature = signature
		this.defineKeys()
		this.refreshPresets()
	}

	// ---- the wire -----------------------------------------------------------------------------------------------

	initSocket() {
		if (this.socket) {
			this.socket.destroy()
			this.socket = null
		}
		const target = connectionTarget(this.config)
		if (!target) {
			this.updateStatus(InstanceStatus.BadConfig, 'Pick the desk on the network, or type its address')
			return
		}
		this.buffer = ''
		this.dropPending('the connection was reopened')
		this.connection++
		this.socket = this.socketFactory(target.host, target.port)
		this.socket.on('status_change', (status, message) => {
			this.updateStatus(status, message)
			if (status === InstanceStatus.Ok) {
				// The connection names itself and its module, so the caller's history reads "GO from FOH deck"
				// and the desk's Remote page can say which module version each deck runs.
				this.send(`HELLO ${this.helloName()} module=${MODULE_VERSION}`)
				// A desk with a pairing token (Remote page, TRUST) runs a verb only from a connection that proved
				// it. Round 87: a desk says NONCE as its second line and the module answers AUTH-PROOF — the token
				// never crosses the network. Round 89: with no NONCE by the wait's end the module asks for one; the
				// token itself (plain AUTH) goes only to a desk on this machine that cannot give one.
				this.authed = false
				this.heardNonce = false
				this.settled = false
				this.paired = false
				this.readsAsked = false
				this.proofRefused = false
				this.connection++
				clearTimeout(this.authTimer)
				// Round 91 (ADR-016): a desk with a token shows its state only to a paired connection — it says NONCE first
				// and no STATE until the proof is answered OK — so with a token the module pairs before it reads. With none
				// there is nothing to prove: the reads go at once, and a desk that says NONCE is told the token is needed.
				if (pairingToken(this.config)) {
					this.authTimer = setTimeout(() => this.noNonce(), this.nonceWaitMs)
					this.authTimer.unref?.()
				} else this.whenSettled()
			} else {
				// Feedbacks reset on disconnect: a dead key must not stay green. Round 91: a desk whose token changed closes
				// the connection after its last line, so no key stays lit from a STATE the desk no longer sends.
				this.paired = false
				this.state = emptyState()
				this.standbyId = ''
				this.dropPending('the connection dropped')
				this.setVariableValues(variableValues(this.state))
				this.checkAllFeedbacks()
			}
		})
		this.socket.on('error', (err) => this.log('error', `Connection error: ${err.message}`))
		this.socket.on('data', (data) => this.onData(data.toString('utf8')))
	}

	/** Bytes from the desk: whole lines, STATE and ERR read, OK and ERR matched to the line they answer, ACTION fed to the recorder. */
	onData(text) {
		this.buffer += text
		let idx
		while ((idx = this.buffer.indexOf('\n')) >= 0) {
			const line = this.buffer.slice(0, idx).trim()
			this.buffer = this.buffer.slice(idx + 1)
			this.onLine(line)
		}
		if (this.buffer.length > 4_000_000) this.buffer = '' // a line that never ends is not the desk's
	}

	/** The name the desk reads from HELLO — what AUTH-PROOF's HMAC covers with the nonce. */
	helloName() {
		return this.label ?? 'Companion'
	}

	/**
	 * Where the connection went: the address the socket reached when it says, else the host as configured. Only an
	 * address of this machine counts as one (isLoopback), so a name like localhost counts only once the socket says.
	 */
	deskAddress() {
		return String(this.socket?._socket?.remoteAddress ?? connectionTarget(this.config)?.host ?? '')
	}

	/**
	 * Round 87: the desk's nonce for this connection. Round 89: proved only when it is a nonce a desk makes (32 lowercase
	 * hex); anything else gets no proof. Either way the connection heard one, so plain AUTH never follows on it.
	 */
	onNonce(nonce) {
		this.heardNonce = true
		clearTimeout(this.authTimer)
		this.authTimer = null
		if (this.proofRefused) return // the desk said this token is not its own: a fresh nonce is not proved with it again
		if (!pairingToken(this.config)) {
			// Round 91 (ADR-016): the desk wants a token this connection does not have — it reads no state and runs no verb.
			this.log('warn', NEEDS_TOKEN_WORDS)
			this.updateStatus(InstanceStatus.BadConfig, NEEDS_TOKEN_WORDS)
			return
		}
		if (!NONCE_SHAPE.test(nonce)) {
			const words = "The desk's NONCE is not 32 hex — no proof sent; the token stays here"
			this.log('warn', words)
			this.updateStatus(InstanceStatus.UnknownWarning, words)
			this.whenSettled() // nothing it can prove: what an unpaired connection may read is read
			return
		}
		this.authenticate(nonce)
	}

	/**
	 * Round 89: the wait ended with no NONCE (a desk that has nothing for this connection to prove says none): the module
	 * asks for one. Any OK says the desk speaks NONCE, so plain AUTH never follows it; a nonce in it of 32 hex is proved,
	 * anything else is not. Only an ERR (a desk before round 87) leaves plain AUTH, and only to a desk on this machine —
	 * another machine's keeps the token here and says why. The ask's ERR is an answer, not a fault: no last_error.
	 */
	noNonce() {
		this.authTimer = null
		if (this.authed || this.heardNonce || !pairingToken(this.config) || !this.socket?.isConnected) return
		this.ask('NONCE', { quiet: true })
			.then((reply) => {
				if (this.authed || this.heardNonce) return
				if (/^OK(\s|$)/.test(reply)) return this.onNonce(reply.slice(2).trim())
				if (isLoopback(this.deskAddress())) return this.authenticate(null)
				this.log('warn', NO_PROOF_WORDS)
				this.updateStatus(InstanceStatus.UnknownWarning, NO_PROOF_WORDS)
				this.whenSettled() // the desk may be open: what waited for pairing is said, the token is not
			})
			.catch(() => {})
	}

	/**
	 * Round 87: AUTH-PROOF for a nonce, or plain AUTH with none. Round 89: plain AUTH only to an address of this machine,
	 * and never on a connection that heard a NONCE. Round 91 (ADR-016): asked, so its answer is seen — what reads the desk
	 * waits for its OK (onAuthAnswer); an ERR is said by onLine (trustProblem) and the desk's fresh NONCE is proved again.
	 */
	authenticate(nonce) {
		clearTimeout(this.authTimer)
		this.authTimer = null
		const token = pairingToken(this.config)
		if (!token || !this.socket?.isConnected) return
		let line
		if (nonce) {
			if (!NONCE_SHAPE.test(nonce)) return
			line = `AUTH-PROOF ${authProof(token, nonce, this.helloName())}`
		} else if (this.authed || this.heardNonce || !isLoopback(this.deskAddress())) return // said once, to this machine only
		else line = `AUTH ${token}`
		this.authed = true
		const connection = this.connection
		this.ask(line)
			.then((reply) => this.onAuthAnswer(reply, connection))
			.catch(() => {
				if (connection === this.connection) this.whenSettled() // no answer in time: nothing more to wait for on this connection
			})
	}

	/**
	 * Round 91: the desk's answer to the proof settles the pairing — OK paired (or OK open, a desk that asks for none)
	 * pairs the connection; "wrong token" refuses it (onLine marks that as the line arrives, before the desk's fresh NONCE
	 * behind it is read); either way the reads and the recorder go. An answer to an older connection's proof settles
	 * nothing here.
	 */
	onAuthAnswer(reply, connection = this.connection) {
		if (connection !== this.connection) return
		if (/^OK(\s|$)/.test(reply)) this.paired = true
		this.whenSettled()
	}

	/**
	 * Round 91 (ADR-016): what waits for the pairing to settle, once per connection — the reads (round 74: NAV, the rails
	 * and the pages for the Navigator and its presets) and the recorder re-armed after a reconnect. The desk's STATE needs
	 * no ask: a paired connection hears it as the line after OK paired, and every push after.
	 */
	whenSettled() {
		if (this.settled || !this.socket?.isConnected) return
		this.settled = true
		this.askReads()
		if (this.recording) this.send('RECORD ON')
	}

	/** Round 91: the reads the desk leaves open — NAV, for the Navigator's rails and pages — asked once per connection. */
	askReads() {
		if (this.readsAsked || !this.socket?.isConnected) return
		this.readsAsked = true
		this.ask('NAV').then((reply) => this.onNav(reply)).catch(() => {})
	}

	onLine(line) {
		if (line.startsWith('STATE ')) {
			// Round 91: a STATE before any NONCE is a greeting — a desk that has nothing to keep from this connection (open,
			// this machine trusted, or a desk before round 91), so the open reads go now; the recorder waits for the pairing.
			if (!this.heardNonce) this.askReads()
			return this.onState(line.slice(6))
		}
		// Round 87: the desk's nonce for this connection — answered with AUTH-PROOF when the config holds a token.
		if (line.startsWith('NONCE ')) return this.onNonce(line.slice(6).trim())
		if (line.startsWith('ACTION ')) return this.onAction(line.slice(7).trim())
		// Round 89: the ERR a desk before round 87 gives the module's own NONCE ask is that ask's answer, not a fault.
		if (line.startsWith('ERR') && this.pending[0]?.quiet) this.log('debug', line)
		else if (line.startsWith('ERR')) {
			// Round 91: only a proof is answered "wrong token" — the desk's fresh NONCE behind it is not proved with the same token.
			if (/^ERR\s+wrong token/i.test(line)) this.proofRefused = true
			this.log('warn', line)
			this.setVariableValues({ last_error: line.slice(4).trim() })
			// Round 91: "not paired" on a connection that holds a token and was never paired — a press that went before the
			// proof's answer, a desk that offered no proof — is said in the log and last_error, and the status stays as the
			// pairing set it; only on a connection the desk paired is it a token the desk no longer takes.
			const trust = trustProblem(line, pairingToken(this.config).length > 0, this.paired)
			if (trust) this.updateStatus(InstanceStatus.BadConfig, trust) // the connection is up, the desk will not run a verb from it: the config is what needs a hand
		}
		if (line.startsWith('OK') || line.startsWith('ERR')) this.answer(line)
	}

	onState(json) {
		let parsed
		try {
			parsed = JSON.parse(json)
		} catch (e) {
			this.log('warn', `Bad STATE payload: ${e.message}`)
			return
		}
		this.state = parsed && typeof parsed === 'object' ? parsed : emptyState()
		this.standbyId = this.state.cuestack?.standby?.id ?? ''
		this.setVariableValues({ ...variableValues(this.state), ...this.nav.variables() })
		this.checkAllFeedbacks()
		this.refreshShowLists()
		// Round 74: the desk moved — with FOLLOW on, the Navigator turns with it.
		const nav = this.state.nav
		if (nav && typeof nav === 'object') this.nav.deskMoved(nav.page ?? '', nav.run === true).catch(() => {})
	}

	/** The reply to NAV: the Navigator learns the desk's rails and pages, and gets its presets for them. */
	onNav(reply) {
		const info = payload(reply)
		if (!info) return
		this.navInfo = info
		this.nav.learnDesk(info)
		this.refreshPresets()
	}

	/** The Navigator changed: its variables, its feedbacks, and the deck's whereabouts told to the desk. */
	onNavChanged(nav) {
		this.setVariableValues(nav.variables())
		this.checkFeedbacks('nav_slot_on', 'nav_slot_empty', 'nav_slot_tone_is', 'nav_slot_drawer', 'nav_slot_disabled', 'nav_level_is', 'nav_mode_run', 'nav_follow_on', 'nav_rail_is', 'nav_page_is')
		const where = nav.where
		if (where !== this.told && this.socket?.isConnected) {
			this.told = where
			this.send(`NAV DECK ${where}`)
		}
	}

	send(cmd) {
		if (this.socket?.isConnected) {
			this.pending.push(null) // every line the desk hears is answered once, in order: a press takes its place in the queue
			this.socket.send(cmd + '\n')
		} else this.log('warn', `Not connected — dropped: ${cmd}`)
	}

	/** A line the caller wants the answer to: resolved with the desk's OK … or ERR … reply, in order; rejected on a timeout or a drop. */
	ask(cmd, { quiet = false } = {}) {
		if (!this.socket?.isConnected) return Promise.reject(new Error(`Not connected — dropped: ${cmd}`))
		return new Promise((resolve, reject) => {
			const entry = { resolve, reject, timer: null, quiet } // quiet: an ERR to it is its answer, said in no warning or variable
			entry.timer = setTimeout(() => {
				const at = this.pending.indexOf(entry)
				if (at >= 0) this.pending[at] = null // its reply, when it comes, keeps the order
				reject(new Error(`No answer to ${cmd} in ${this.askTimeoutMs} ms`))
			}, this.askTimeoutMs)
			entry.timer.unref?.()
			this.pending.push(entry)
			this.socket.send(cmd + '\n')
		})
	}

	/** The desk's reply: the oldest line waiting gets it. */
	answer(line) {
		const entry = this.pending.shift()
		if (!entry) return
		clearTimeout(entry.timer)
		entry.resolve(line)
	}

	dropPending(why) {
		clearTimeout(this.authTimer)
		this.authTimer = null
		const waiting = this.pending
		this.pending = []
		for (const entry of waiting) {
			if (!entry) continue
			clearTimeout(entry.timer)
			entry.reject(new Error(why))
		}
		for (const w of this.actionWaiters.splice(0)) w.reject(new Error(why))
		this.told = ''
	}

	// ---- round 74: the recorder and learn ---------------------------------------------------------------------

	/** Companion's Action Recorder opened or closed on a button of this connection: the desk feeds its actions as ACTION lines meanwhile. */
	handleStartStopRecordActions(isRecording) {
		this.recording = !!isRecording
		this.send(this.recording ? 'RECORD ON' : 'RECORD OFF')
		this.checkFeedbacks('nav_recording')
	}

	/** An ACTION line: the desk did something, written as the line that reproduces it — into the button being recorded, and to any key learning its line. */
	onAction(line) {
		if (line.length === 0) return
		this.lastAction = line
		this.setVariableValues({ last_action: line })
		if (this.recording) this.recordAction({ actionId: 'raw', options: { line } }, line)
		for (const w of this.actionWaiters.splice(0)) w.resolve(line)
	}

	/** The next ACTION line the desk feeds — a key learning its line asks the desk to record meanwhile; null when the learn is abandoned. */
	nextAction(signal) {
		const wasRecording = this.recording
		if (!wasRecording) this.send('RECORD ON')
		return new Promise((resolve) => {
			const waiter = {
				resolve: (line) => { finish(); resolve(line) },
				reject: () => { finish(); resolve(null) },
			}
			const finish = () => {
				const at = this.actionWaiters.indexOf(waiter)
				if (at >= 0) this.actionWaiters.splice(at, 1)
				if (!wasRecording && this.actionWaiters.length === 0 && !this.recording) this.send('RECORD OFF')
			}
			this.actionWaiters.push(waiter)
			signal?.addEventListener?.('abort', () => waiter.reject(), { once: true })
		})
	}
}

export default PatternsInstance

/**
 * Round 89: an address of this machine — 127.0.0.0/8, ::1, or 127.x mapped into IPv6 — the only place the module sends
 * the token itself. A name is not an address.
 */
export function isLoopback(address) {
	const a = String(address ?? '').trim().toLowerCase().replace(/^\[|\]$/g, '')
	if (a === '::1' || a === '0:0:0:0:0:0:0:1') return true
	const v4 = a.startsWith('::ffff:') ? a.slice(7) : a
	return /^127\.\d{1,3}\.\d{1,3}\.\d{1,3}$/.test(v4)
}

/** The pairing token as the wire carries it: trimmed, or '' when the config has none. */
export function pairingToken(config) {
	return String(config?.token ?? '').trim()
}

/**
 * Round 87: the proof the desk asks for instead of the token — HMAC-SHA256 with the token as compared (no dashes or
 * spaces, upper case) as the key, over the nonce followed by the HELLO name, in lowercase hex.
 */
export function authProof(token, nonce, name) {
	const key = String(token ?? '').replace(/[-\s]/g, '').toUpperCase()
	return createHmac('sha256', key).update(String(nonce ?? '') + String(name ?? ''), 'utf8').digest('hex')
}

/**
 * The words for Companion's status when the desk refuses the connection's verbs or reads over trust: the token is wrong;
 * the desk asks for one and the config has none (round 91: a desk with a token shows its state only to a paired
 * connection); or the connection was paired and the desk no longer takes its token — NEW TOKEN on the desk since. A
 * "not paired" to a connection that holds a token and was never paired is the pairing's own business (under way, or
 * said already by its own words): null, as for every other ERR.
 */
export function trustProblem(errLine, hasToken = false, paired = false) {
	const text = String(errLine ?? '')
	if (/^ERR\s+wrong token/i.test(text)) return "The pairing token is not this desk's — Remote page, TRUST, on the desk"
	if (/^ERR\s+not paired/i.test(text)) return paired ? TOKEN_NOT_TAKEN_WORDS : hasToken ? null : NEEDS_TOKEN_WORDS
	return null
}

/** Upgrade scripts, oldest first; none yet — every id of 1.x, 2.x and 3.x is kept as it was. */
export const UpgradeScripts = []
