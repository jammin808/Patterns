import test from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { InstanceStatus } from '@companion-module/base'
import { validateManifest } from '@companion-module/base/manifest'
import { sanitisePresetDefinitions } from '../node_modules/@companion-module/host/dist/internal/presets.js'
import { boot, pressAction, askFeedback, sampleState, answerEach } from './harness.mjs'
import { allLines } from './emit-lines.mjs'
import { variableDefinitions } from '../src/variables.js'
import { variableValues, emptyState } from '../src/state.js'
import { connectionTarget, configFields, GROUPS } from '../src/config.js'
import { COLOURS, STATES, style } from '../src/palette.js'
import { MODULE_VERSION, pairingToken, trustProblem, authProof, isLoopback, NO_PROOF_WORDS, NEEDS_TOKEN_WORDS, TOKEN_NOT_TAKEN_WORDS } from '../src/main.js'
import { NAV_SLOTS } from '../src/nav.js'

const manifest = JSON.parse(readFileSync(new URL('../companion/manifest.json', import.meta.url), 'utf8'))
const pkg = JSON.parse(readFileSync(new URL('../package.json', import.meta.url), 'utf8'))

test('the manifest is one Companion 5 accepts, and its bonjour query has its config field', () => {
	validateManifest(manifest, false)
	assert.equal(manifest.type, 'connection')
	assert.equal(manifest.version, pkg.version)
	assert.equal(manifest.version, MODULE_VERSION)
	assert.match(manifest.runtime.type, /^node2[26]$/)
	const bonjourFields = configFields().filter((f) => f.type === 'bonjour-device').map((f) => f.id)
	for (const id of Object.keys(manifest.bonjourQueries)) assert.ok(bonjourFields.includes(id), `bonjour query ${id} has no bonjour-device field`)
	assert.equal(manifest.bonjourQueries.desk.type, 'patterns')
})

test('the module boots on the real base, says HELLO with its label and version, and hands Companion its definitions', async () => {
	const b = await boot()
	assert.equal(b.lines()[0], `HELLO FOH deck module=${MODULE_VERSION}`)
	assert.ok(Object.keys(b.ctx.actions).length > 80, 'actions')
	assert.ok(Object.keys(b.ctx.feedbacks).length > 60, 'feedbacks')
	assert.ok(b.ctx.structure.length > 20, 'sections')
	assert.ok(b.ctx.statuses.some((s) => s.status === InstanceStatus.Ok))
	assert.ok(!Array.isArray(b.ctx.variableDefs), 'variable definitions are an object, as base 2 wants')
})

test('a pairing token in the config answers the desk\'s NONCE with AUTH-PROOF (round 87); without one nothing more is said; a refusal over trust is a bad-config status with the words', async () => {
	const paired = await boot({ config: { host: '10.0.0.5', port: 9697, token: ' k7qm-3xwd-p9ra ' } })
	assert.equal(paired.lines()[0], `HELLO FOH deck module=${MODULE_VERSION}`)
	assert.ok(!paired.lines().some((l) => l.startsWith('AUTH')), 'nothing until the nonce, or the wait')
	paired.socket.receive('STATE {}\nNONCE 00ff00ff00ff00ff00ff00ff00ff00ff\n')
	const proof = paired.lines().find((l) => l.startsWith('AUTH-PROOF '))
	assert.equal(proof, 'AUTH-PROOF ' + authProof('k7qm-3xwd-p9ra', '00ff00ff00ff00ff00ff00ff00ff00ff', 'FOH deck'))
	assert.equal(authProof('k7qm-3xwd-p9ra', 'n', 'FOH deck'), authProof('K7QM3XWDP9RA', 'n', 'FOH deck'), 'dashes and case do not matter')
	assert.match(proof, /^AUTH-PROOF [0-9a-f]{64}$/)
	assert.ok(!paired.lines().some((l) => l.startsWith('AUTH k7qm')), 'the token itself never goes out to a desk that sent a nonce')
	const open = await boot()
	assert.ok(!open.lines().some((l) => l.startsWith('AUTH')), 'no token, no AUTH')
	assert.equal(pairingToken({}), '')
	assert.equal(pairingToken({ token: null }), '')
	assert.ok(configFields().find((f) => f.id === 'token' && f.type === 'textinput'), 'the token field')
	assert.equal(trustProblem('ERR unknown command'), null)
	assert.match(trustProblem('ERR wrong token — the pairing token is on the desk'), /not this desk's/)
	assert.match(trustProblem('ERR not paired — this desk asks for its pairing token first'), /asks for its pairing token/)
	assert.equal(trustProblem('ERR not paired — this desk shows its state only to a paired connection'), NEEDS_TOKEN_WORDS)
	assert.equal(trustProblem('ERR not paired — this desk asks for its pairing token first', true, true), TOKEN_NOT_TAKEN_WORDS, 'a token the desk no longer takes is not a missing one')
	assert.equal(trustProblem('ERR not paired — this desk asks for its pairing token first', true, false), null, 'a connection with a token that never paired: the pairing says its own words')
	open.socket.receive('ERR not paired — this desk asks for its pairing token first: AUTH <token> on the wire\n')
	const last = open.ctx.statuses[open.ctx.statuses.length - 1]
	assert.equal(last.status, InstanceStatus.BadConfig)
	assert.match(last.message, /pairing token/)
	assert.equal(open.ctx.variables.last_error.startsWith('not paired'), true)
})

/** A desk's answer to each line: OK, and what it says to NONCE (a round 87 desk: OK <hex>; an older one: ERR). */
const deskBefore87 = (line) => (line === 'NONCE' ? 'ERR unknown command: NONCE' : 'OK')
const deskFrom87 = (nonce) => (line) => (line === 'NONCE' ? 'OK ' + nonce : 'OK')
const NONCE = '0123456789abcdef0123456789abcdef'
const plainAuth = (b) => b.lines().filter((l) => /^AUTH\s/.test(l))

test('round 89: the token itself goes plain only to a desk on this machine — another machine\'s desk with no proof to give keeps it here, with the words', async () => {
	// An older desk on another machine: no NONCE, and ERR to the module's NONCE ask. Nothing of the token goes.
	const far = await boot({ config: { host: '10.0.0.5', port: 9697, token: 'k7qm-3xwd-p9ra' }, nonceWaitMs: 0 })
	await new Promise((r) => setTimeout(r, 10))
	assert.ok(far.lines().includes('NONCE'), 'no NONCE by the wait: the module asks for one')
	await answerEach(far, deskBefore87)
	assert.deepEqual(plainAuth(far), [], 'no plain AUTH to another machine')
	assert.ok(!far.lines().some((l) => l.startsWith('AUTH-PROOF')), 'nothing to prove')
	assert.ok(!far.lines().some((l) => l.includes('k7qm') || l.includes('K7QM')), 'the token is in no line')
	const said = far.ctx.statuses[far.ctx.statuses.length - 1]
	assert.equal(said.status, InstanceStatus.UnknownWarning)
	assert.equal(said.message, NO_PROOF_WORDS)
	assert.ok(!String(far.ctx.variables.last_error ?? '').includes('NONCE'), 'the ERR to the module\'s own NONCE ask is its answer, not a fault')

	// The same older desk on this machine: plain AUTH, once.
	const near = await boot({ config: { host: '127.0.0.1', port: 9697, token: 'k7qm-3xwd-p9ra' }, nonceWaitMs: 0 })
	await new Promise((r) => setTimeout(r, 10))
	await answerEach(near, deskBefore87)
	assert.deepEqual(plainAuth(near), ['AUTH k7qm-3xwd-p9ra'], 'this machine\'s older desk gets the token, once')

	// The socket's own address decides, never the name typed: localhost that reached another machine gets nothing.
	const named = await boot({ config: { host: 'localhost', port: 9697, token: 'k7qm-3xwd-p9ra' }, nonceWaitMs: 0, remoteAddress: '10.0.0.5' })
	await new Promise((r) => setTimeout(r, 10))
	await answerEach(named, deskBefore87)
	assert.deepEqual(plainAuth(named), [])
	const mapped = await boot({ config: { host: 'localhost', port: 9697, token: 'k7qm-3xwd-p9ra' }, nonceWaitMs: 0, remoteAddress: '::ffff:127.0.0.1' })
	await new Promise((r) => setTimeout(r, 10))
	await answerEach(mapped, deskBefore87)
	assert.deepEqual(plainAuth(mapped), ['AUTH k7qm-3xwd-p9ra'])

	assert.ok(isLoopback('127.0.0.1') && isLoopback('127.4.5.6') && isLoopback('::1') && isLoopback('[::1]') && isLoopback('::ffff:127.0.0.1'))
	assert.ok(!isLoopback('10.0.0.5') && !isLoopback('localhost') && !isLoopback('128.0.0.1') && !isLoopback('') && !isLoopback('::ffff:10.0.0.5'))
})

test('round 89: AUTH-PROOF answers only a nonce of 32 lowercase hex, and a connection that heard a NONCE never sends the token', async () => {
	// A desk from round 87 that said no NONCE (it had nothing for this connection to prove) answers the ask with one: proved.
	const asked = await boot({ config: { host: '10.0.0.5', port: 9697, token: 'k7qm-3xwd-p9ra' }, nonceWaitMs: 0 })
	await new Promise((r) => setTimeout(r, 10))
	await answerEach(asked, deskFrom87(NONCE))
	assert.ok(asked.lines().includes('AUTH-PROOF ' + authProof('k7qm-3xwd-p9ra', NONCE, 'FOH deck')))
	assert.deepEqual(plainAuth(asked), [])

	// A NONCE that is not one a desk makes is not proved — and the token never follows, even on this machine.
	for (const bad of ['xyz', '0123456789ABCDEF0123456789ABCDEF', '0123456789abcdef0123456789abcde', '0123456789abcdef0123456789abcdef00']) {
		const odd = await boot({ config: { host: '127.0.0.1', port: 9697, token: 'k7qm-3xwd-p9ra' } })
		odd.socket.receive(`NONCE ${bad}\n`)
		odd.inst.noNonce()                                                                     // the wait's end, at once
		await new Promise((r) => setTimeout(r, 10))
		assert.ok(!odd.lines().some((l) => l.startsWith('AUTH')), `nothing answers NONCE ${bad}`)
		assert.ok(!odd.lines().includes('NONCE'), 'a connection that heard a NONCE does not ask for another')
		const said = odd.ctx.statuses[odd.ctx.statuses.length - 1]
		assert.equal(said.status, InstanceStatus.UnknownWarning)
		assert.match(said.message, /not 32 hex — no proof sent; the token stays here/)
	}

	// Any OK to the module's own NONCE ask says the desk speaks NONCE: one that is not a nonce — a word, two words, a bare
	// OK — is no proof either, and no plain AUTH follows it, even on this machine. Only an ERR leaves plain AUTH.
	for (const reply of ['OK not-a-nonce', 'OK ' + NONCE + ' more', 'OK']) {
		const okOdd = await boot({ config: { host: '127.0.0.1', port: 9697, token: 'k7qm-3xwd-p9ra' }, nonceWaitMs: 0 })
		await new Promise((r) => setTimeout(r, 10))
		await answerEach(okOdd, (line) => (line === 'NONCE' ? reply : 'OK'))
		assert.ok(!okOdd.lines().some((l) => l.startsWith('AUTH')), `nothing answers "${reply}"`)
		assert.match(okOdd.ctx.statuses[okOdd.ctx.statuses.length - 1].message, /not 32 hex — no proof sent; the token stays here/)
	}
})

const settle = () => new Promise((r) => setTimeout(r, 10))

test('round 91 — the module pairs before it reads: a desk that says NONCE first and no STATE gets the proof, and NAV and the recorder wait for its OK paired; the greeting fills the keys', async () => {
	const b = await boot({ config: { host: '10.0.0.5', port: 9697, token: 'k7qm-3xwd-p9ra' }, state: null })
	b.inst.recording = true // a recorder open across the reconnect
	assert.deepEqual(b.lines(), [`HELLO FOH deck module=${MODULE_VERSION}`], 'nothing is read before the pairing settles')
	b.socket.receive(`NONCE ${NONCE}\n`) // ADR-016: the desk's first line, no STATE before it
	const proof = 'AUTH-PROOF ' + authProof('k7qm-3xwd-p9ra', NONCE, 'FOH deck')
	assert.deepEqual(b.lines(), [`HELLO FOH deck module=${MODULE_VERSION}`, proof])
	b.socket.receive('OK\nOK paired\n') // HELLO's answer, then the proof's
	await settle()
	assert.deepEqual(b.lines().slice(2), ['NAV', 'RECORD ON'], 'the reads and the recorder once paired, once each')
	assert.equal(b.ctx.statuses.at(-1).status, InstanceStatus.Ok)
	assert.equal(b.ctx.variables.show ?? '', '', 'no STATE heard yet')
	b.socket.receive('STATE ' + JSON.stringify(sampleState()) + '\n') // the greeting, the line after OK paired
	assert.equal(b.ctx.variables.show, 'Gala')
	const navReply = { rails: [{ id: 'Plan', label: 'PLAN', hue: '#6E9BFF', pages: ['Cues', 'Looks'] }], pages: [{ header: 'Cues', rail: 'Plan', hue: '#6E9BFF', settings: true }, { header: 'Looks', rail: 'Plan', hue: '#6E9BFF', settings: false }], desk: { page: 'Cues', rail: 'PLAN', run: false } }
	b.socket.receive('OK ' + JSON.stringify(navReply) + '\nOK recording\n')
	await settle()
	assert.deepEqual(b.inst.navInfo.rails.map((r) => r.label), ['PLAN'], 'the Navigator filled after the pairing')
	assert.ok(b.ctx.presets.nav_page_Looks, 'and its presets')

	// A press that went before the proof's answer is refused as unpaired: the pairing is under way, so the status waits for
	// the proof's own answer; once settled, a refusal as unpaired is a token the desk no longer takes (NEW TOKEN since).
	const raced = await boot({ config: { host: '10.0.0.5', port: 9697, token: 'k7qm-3xwd-p9ra' }, state: null })
	pressAction(raced, 'raw', { line: 'BLACKOUT ON' })
	raced.socket.receive(`NONCE ${NONCE}\n`)
	raced.socket.receive('OK\nERR not paired — this desk asks for its pairing token first\nOK paired\n') // HELLO's, the press's, the proof's
	await settle()
	assert.ok(!raced.ctx.statuses.some((s) => s.status === InstanceStatus.BadConfig), 'a press that raced the proof is no bad config')
	assert.ok(raced.ctx.variables.last_error.startsWith('not paired'), 'it is still said')
	assert.ok(raced.lines().includes('NAV'))
	raced.socket.receive('OK {}\n') // NAV's
	pressAction(raced, 'raw', { line: 'BLACKOUT ON' })
	raced.socket.receive('ERR not paired — this desk asks for its pairing token first\n') // the desk's token changed since
	assert.equal(raced.ctx.statuses.at(-1).status, InstanceStatus.BadConfig)
	assert.equal(raced.ctx.statuses.at(-1).message, TOKEN_NOT_TAKEN_WORDS)
})

test('round 91 — a desk that greets with STATE before any NONCE has nothing to keep from the connection: NAV goes at the greeting, the recorder waits for the proof', async () => {
	const b = await boot({ config: { host: '10.0.0.5', port: 9697, token: 'k7qm-3xwd-p9ra' }, state: null })
	b.inst.recording = true
	b.socket.receive('STATE ' + JSON.stringify(sampleState()) + '\n') // an open desk, this machine trusted, or a desk before round 91
	assert.deepEqual(b.lines(), [`HELLO FOH deck module=${MODULE_VERSION}`, 'NAV'], 'the Navigator is not held for the NONCE wait')
	assert.equal(b.ctx.variables.show, 'Gala')
	b.socket.receive(`NONCE ${NONCE}\n`) // a desk before round 91 says its nonce after the greeting
	const proof = 'AUTH-PROOF ' + authProof('k7qm-3xwd-p9ra', NONCE, 'FOH deck')
	assert.deepEqual(b.lines().slice(2), [proof])
	b.socket.receive('OK\nOK {}\nOK paired\n') // HELLO's, NAV's, the proof's
	await settle()
	assert.ok(b.lines().slice(3).includes('RECORD ON'), 'the recorder once paired')
	assert.equal(b.lines().filter((l) => l === 'NAV').length, 1, 'NAV not asked twice')
})

test('round 91 — the pairing settles at its edges: a proof never answered, a desk that offers no proof and a nonce that is not a desk\'s each settle it, and none of them is called a token the desk no longer takes', async () => {
	// The proof's answer never comes: the connection stops waiting, and the reads the desk leaves open are asked.
	const slow = await boot({ config: { host: '10.0.0.5', port: 9697, token: 'k7qm-3xwd-p9ra' }, state: null })
	slow.inst.askTimeoutMs = 20
	slow.socket.receive(`NONCE ${NONCE}\nOK\n`) // the nonce, HELLO's answer; the proof's never comes
	await new Promise((r) => setTimeout(r, 80))
	assert.ok(slow.lines().includes('NAV'), 'settled when the proof went unanswered')
	assert.equal(slow.inst.paired, false)

	// A desk on another machine before round 87 offers no proof: settled with its words, and a refusal as unpaired after it
	// keeps them — the token was never taken, so it cannot be one the desk no longer takes.
	const far = await boot({ config: { host: '10.0.0.5', port: 9697, token: 'k7qm-3xwd-p9ra' }, nonceWaitMs: 0 })
	await settle()
	await answerEach(far, deskBefore87)
	assert.ok(far.lines().includes('NAV'))
	pressAction(far, 'raw', { line: 'BLACKOUT ON' })
	far.socket.receive('ERR not paired — this desk asks for its pairing token first\n')
	assert.equal(far.ctx.statuses.at(-1).message, NO_PROOF_WORDS)
	assert.ok(far.ctx.variables.last_error.startsWith('not paired'), 'still said')

	// A nonce that is not 32 hex: no proof, settled with its words, and they stand through a refusal as unpaired.
	const odd = await boot({ config: { host: '10.0.0.5', port: 9697, token: 'k7qm-3xwd-p9ra' }, state: null })
	odd.socket.receive('NONCE xyz\nOK\n')
	await settle()
	assert.ok(odd.lines().includes('NAV'))
	odd.socket.receive('OK {}\n') // NAV's
	pressAction(odd, 'raw', { line: 'BLACKOUT ON' })
	odd.socket.receive('ERR not paired — this desk shows its state only to a paired connection\n')
	assert.match(odd.ctx.statuses.at(-1).message, /not 32 hex — no proof sent/)
	assert.ok(!odd.ctx.statuses.some((s) => s.message === TOKEN_NOT_TAKEN_WORDS))
})

test('round 91 — NEW TOKEN on the desk: the paired connection hears why and is closed, its keys go dark, and back on the wire the old token is refused once and not proved again', async () => {
	const b = await boot({ config: { host: '10.0.0.5', port: 9697, token: 'k7qm-3xwd-p9ra' }, state: null })
	b.socket.receive(`NONCE ${NONCE}\nOK\nOK paired\n`)
	b.socket.receive('STATE ' + JSON.stringify(sampleState()) + '\n') // the greeting
	await settle()
	b.socket.receive('OK {}\n') // NAV's
	assert.equal(b.ctx.variables.show, 'Gala')
	assert.equal(b.inst.paired, true)

	b.socket.receive("ERR not paired — the desk's pairing token changed (NEW TOKEN on its Remote page, TRUST): this connection is closed; connect again and prove the new token\n")
	assert.deepEqual(b.ctx.statuses.at(-1), { status: InstanceStatus.BadConfig, message: TOKEN_NOT_TAKEN_WORDS })
	b.socket.isConnected = false
	b.socket.emit('status_change', InstanceStatus.Disconnected, 'closed by the desk')
	assert.notEqual(b.ctx.statuses.at(-1).status, InstanceStatus.Ok)
	assert.equal(b.ctx.variables.show, '', 'no key stays lit from a STATE the desk no longer sends')

	// Back on the wire: a fresh nonce, the old token's proof refused, and the desk's next nonce not proved with it again.
	const before = b.lines().length
	b.socket.isConnected = true
	b.socket.emit('status_change', InstanceStatus.Ok, undefined)
	const fresh = 'fedcba9876543210fedcba9876543210'
	b.socket.receive(`NONCE ${fresh}\n`)
	b.socket.receive("OK\nERR wrong token — the pairing token is on the desk's Remote page, TRUST\nNONCE 00112233445566778899aabbccddeeff\n")
	await settle()
	assert.equal(b.ctx.statuses.at(-1).status, InstanceStatus.BadConfig)
	assert.match(b.ctx.statuses.at(-1).message, /not this desk's/)
	assert.equal(b.lines().slice(before).filter((l) => l.startsWith('AUTH-PROOF')).length, 1, 'one proof per connection once the token is refused')
	assert.equal(b.inst.paired, false)
})

test('round 91 — no token on a desk that says NONCE: the status says the token is needed, not the wrong-token words, and NAV, which the desk leaves open, still fills the Navigator', async () => {
	const b = await boot({ state: null })
	assert.deepEqual(b.lines(), [`HELLO FOH deck module=${MODULE_VERSION}`, 'NAV'], 'nothing to prove: the reads go at once')
	b.socket.receive(`NONCE ${NONCE}\n`)
	const said = b.ctx.statuses.at(-1)
	assert.equal(said.status, InstanceStatus.BadConfig)
	assert.equal(said.message, NEEDS_TOKEN_WORDS)
	assert.doesNotMatch(said.message, /not this desk's/)
	assert.ok(!b.lines().some((l) => l.startsWith('AUTH')), 'nothing to prove with')
	const navReply = { rails: [{ id: 'Plan', label: 'PLAN', hue: '#6E9BFF', pages: ['Cues'] }], pages: [{ header: 'Cues', rail: 'Plan', hue: '#6E9BFF', settings: true }], desk: { page: 'Cues', rail: 'PLAN', run: false } }
	b.socket.receive('OK\nOK ' + JSON.stringify(navReply) + '\n')
	await settle()
	assert.deepEqual(b.inst.navInfo.rails.map((r) => r.label), ['PLAN'])
	// A read the desk refuses unpaired says the same words, never the wrong-token ones.
	b.socket.receive('ERR not paired — this desk shows its state only to a paired connection: answer its NONCE with AUTH-PROOF first\n')
	assert.equal(b.ctx.statuses.at(-1).message, NEEDS_TOKEN_WORDS)
	assert.ok(b.ctx.variables.last_error.startsWith('not paired'))
})

test('every preset is one the host keeps: its actions, feedbacks and option keys exist, and its layered elements pass the schema', async () => {
	const warnings = []
	global.COMPANION_LOGGER = (source, level, message) => { if (level === 'warn' || level === 'error') warnings.push(message) }
	try {
		const b = await boot()
		const managers = (defs) => ({ getDefinitionIds: () => Object.keys(defs), getDefinition: (id) => defs[id] })
		const result = sanitisePresetDefinitions(managers(b.ctx.actions), managers(b.ctx.feedbacks), b.ctx.structure, b.ctx.presets, manifest.runtime.apiVersion)
		assert.deepEqual(warnings, [])
		assert.equal(Object.keys(result.presets).length, Object.keys(b.ctx.presets).length)
		const timer = result.presets.stage_timer
		assert.equal(timer.type, 'alternatives')
		assert.equal(timer.variants.length, 2)
		assert.equal(timer.variants[0].type, 'layered')
		assert.equal(timer.variants[1].type, 'simple')
		// Every section names presets that exist, and every kept preset sits in one section.
		const inSections = new Set(result.structure.flatMap((s) => s.definitions))
		for (const id of inSections) assert.ok(result.presets[id], `section names ${id}`)
		for (const id of Object.keys(result.presets)) assert.ok(inSections.has(id), `${id} is in a section`)
	} finally {
		delete global.COMPANION_LOGGER
	}
})

test('every variable a key can read is declared, and every declared variable is written from a STATE', () => {
	const declared = new Set(Object.keys(variableDefinitions()))
	const written = new Set(Object.keys(variableValues(sampleState())))
	for (const id of written) assert.ok(declared.has(id), `${id} is written but not declared`)
	for (const id of declared) assert.ok(written.has(id) || id === 'last_error' || id === 'last_action', `${id} is declared but never written`)   // the two written on their own lines, not from a STATE
	const empty = Object.keys(variableValues(emptyState()))
	assert.deepEqual(empty.sort(), [...written].sort(), 'an empty state writes the same ids as a full one')
})

test('every $(patterns:…) on a preset names a declared variable', async () => {
	const b = await boot()
	const declared = new Set(Object.keys(variableDefinitions()))
	const texts = []
	const walk = (v) => {
		if (typeof v === 'string') texts.push(v)
		else if (Array.isArray(v)) v.forEach(walk)
		else if (v && typeof v === 'object') Object.values(v).forEach(walk)
	}
	walk(b.ctx.presets)
	const used = new Set(texts.flatMap((t) => [...t.matchAll(/\$\(patterns:([a-z0-9_]+)\)/g)].map((m) => m[1])))
	for (const id of used) assert.ok(declared.has(id), `$(patterns:${id}) is not a variable`)
	assert.ok(used.size > 60)
})

test('a STATE becomes the variables a key reads, the new blocks included', async () => {
	const b = await boot()
	const v = b.ctx.variables
	assert.equal(v.cue_standby_number, '01.020')
	assert.equal(v.cue_1, '01.020\nKeynote')
	assert.equal(v.cue_2_name, 'Q&A')
	assert.equal(v.look_state, 'EDITED')
	assert.equal(v.look_2, 'Awards')
	assert.equal(v.look_f1, 'Walk-in')
	assert.equal(v.screen_2_pattern, 'TestCard')
	assert.equal(v.timing_offset, '7 MIN LATE')
	assert.equal(v.countdown_text, '1:49 · DOORS IN')
	assert.equal(v.desk_version, '1.9.0')
	assert.equal(v.show, 'Gala')
	assert.equal(v.node_1, 'Caller\nFOH-CALL')
	assert.equal(v.machine_memory_held, '3 held (212 MB): 2 on air, 1 idle — the first lets go in 43 s')
	assert.equal(v.machine_gpu_cache, 'GPU cache 48 MB of 128 MB (212 resources)')
	assert.equal(v.master_fps, '50') // round 80: the rate in force, not the setting
	assert.equal(v.master_rate, '50 fps — following Lobby (50 Hz); set 60')
	assert.equal(v.node_2_kind, 'timer')
	assert.equal(v.nodes_count, '1')
	assert.equal(v.nodes_text, 'Caller FOH-CALL')
	assert.equal(v.twin_role, 'main')
	assert.equal(v.twin_phase, 'inStep')
	assert.equal(v.stage_timer, '1:35')
	assert.equal(v.stage_colour, 'amber')
	assert.equal(v.stage_progress, '83')
	assert.equal(v.stage_pending, 'Wrap up')
	assert.equal(v.stage_segment, '01.020 Keynote')
	assert.equal(v.machine_render_faults, '0')
	assert.equal(v.cue_last_pending, '0')
	assert.equal(v.machine_faulting, 'ok')
	assert.equal(v.machine_live_age, '33 ms')
	assert.equal(v.machine_memory_pressure, 'elevated')
	assert.match(v.inputs_pending, /^Low latency change pending/)
	assert.equal(v.devices_failing, '1')
	assert.equal(v.device_last_reply, 'Projector: POWR: OK — accepted')
	assert.equal(v.device_last_failure, 'Projector: INPUT HDMI 2 — no answer in 2 s (delivered, not accepted)')
	assert.equal(b.inst.standbyId, 'c2')
	assert.ok(b.ctx.checks >= 1, 'every feedback rechecked')
})

test('the feedbacks read the state: looks, screens, cues, nodes, the twin and the stage', async () => {
	const b = await boot()
	assert.equal(askFeedback(b, 'look_on_air', { name: '' }), true)
	assert.equal(askFeedback(b, 'look_on_air', { name: 'Walk-in' }), false)
	assert.equal(askFeedback(b, 'look_edited', { name: '' }), true)
	assert.equal(askFeedback(b, 'look_bank_edited', { n: 2 }), true)
	assert.equal(askFeedback(b, 'look_bank_edited', { n: 1 }), false)
	assert.equal(askFeedback(b, 'look_preview', { name: 'Walk-in' }), true)
	assert.equal(askFeedback(b, 'screen_off_look', { n: 2 }), true)
	assert.equal(askFeedback(b, 'screen_black', { n: 2 }), true)
	assert.equal(askFeedback(b, 'screen_pattern_is', { n: 2, kind: 'test card' }), true)
	assert.equal(askFeedback(b, 'cue_standby_is', { cue: '01.020' }), true)
	assert.equal(askFeedback(b, 'cue_armed', {}), true)
	assert.equal(askFeedback(b, 'running_late', { minutes: 5 }), true)
	assert.equal(askFeedback(b, 'running_late', { minutes: 10 }), false)
	assert.equal(askFeedback(b, 'countdown_running', { phase: 'running' }), true)
	assert.equal(askFeedback(b, 'deck_on_air', { ended: true }), false)
	assert.equal(askFeedback(b, 'device_open', { name: 'Projector' }), true)
	assert.equal(askFeedback(b, 'device_failing', { name: '' }), true)
	assert.equal(askFeedback(b, 'device_failing', { name: 'Projector' }), true)
	assert.equal(askFeedback(b, 'device_failing', { name: 'Lights' }), false)
	assert.equal(askFeedback(b, 'render_faulting', {}), false)
	assert.equal(askFeedback(b, 'live_age_over', { ms: 80 }), false)
	assert.equal(askFeedback(b, 'live_age_over', { ms: 20 }), true, 'the fixture\'s live picture is 33 ms old')
	assert.equal(askFeedback(b, 'memory_pressure_at_least', { level: 'elevated' }), true)
	assert.equal(askFeedback(b, 'inputs_change_pending', {}), true)
	assert.equal(askFeedback(b, 'memory_pressure_at_least', { level: 'high' }), false)
	assert.equal(askFeedback(b, 'slot_empty', { kind: 'look', n: 3 }), true)
	assert.equal(askFeedback(b, 'slot_empty', { kind: 'node', n: 2 }), false)
	assert.equal(askFeedback(b, 'slot_empty', { kind: 'node', n: 3 }), true)
	assert.equal(askFeedback(b, 'node_is', { n: 1, kind: 'caller' }), true)
	assert.equal(askFeedback(b, 'node_is', { n: 1, kind: 'any' }), true)
	assert.equal(askFeedback(b, 'node_is', { n: 2, kind: 'timer' }), false, 'a node not heard lately is not lit as its kind')
	assert.equal(askFeedback(b, 'node_gone', { n: 2 }), true)
	assert.equal(askFeedback(b, 'node_linked', { min: 1 }), true)
	assert.equal(askFeedback(b, 'twin_is', { phase: 'inStep' }), true)
	assert.equal(askFeedback(b, 'twin_role_is', { role: 'main' }), true)
	assert.equal(askFeedback(b, 'stage_colour_is', { colour: 'amber' }), true)
	assert.equal(askFeedback(b, 'stage_colour_is', { colour: 'green' }), false)
	assert.equal(askFeedback(b, 'stage_is', { phase: 'running' }), true)
	assert.equal(askFeedback(b, 'stage_pending', { channel: 'speaker' }), true)
	assert.equal(askFeedback(b, 'stage_pending', { channel: 'crew' }), false)
	assert.equal(askFeedback(b, 'stage_pending', { channel: 'any' }), true)
})

test("round 94 — the speaker's one message: where it is and its receipt read as variables and light a key; a desk that sends none reads empty", async () => {
	const b = await boot()
	const v = b.ctx.variables
	// The fixture's message went through the Stagewatch the stage follows and is on its speaker's screen, waiting.
	assert.equal(v.stage_speaker_from, 'stagewatch')
	assert.equal(v.stage_speaker_ack, 'sent')
	assert.equal(v.stage_speaker_ack_by, '')
	assert.equal(v.stage_pending, 'Wrap up')
	assert.equal(askFeedback(b, 'stage_speaker_ack_is', { ack: 'sent' }), true)
	assert.equal(askFeedback(b, 'stage_speaker_ack_is', { ack: 'done' }), false)
	// The speaker answers on the Stagewatch: the desk says done and by whom, and nothing waits for an ACK any more.
	const answered = JSON.parse(JSON.stringify(b.inst.state))
	answered.stage = { ...answered.stage, pendingSpeaker: '', speakerAck: 'done', speakerAckBy: 'Ana (10.0.0.30)' }
	b.socket.receive('STATE ' + JSON.stringify(answered) + '\n')
	assert.equal(b.ctx.variables.stage_speaker_ack, 'done')
	assert.equal(b.ctx.variables.stage_speaker_ack_by, 'Ana (10.0.0.30)')
	assert.equal(b.ctx.variables.stage_pending, '')
	assert.equal(askFeedback(b, 'stage_speaker_ack_is', { ack: 'done' }), true)
	assert.equal(askFeedback(b, 'stage_pending', { channel: 'speaker' }), false)
	// Refused there: it is on the desk's displays only, and the key says so.
	const refused = JSON.parse(JSON.stringify(b.inst.state))
	refused.stage = { ...refused.stage, pendingSpeaker: 'Wrap up', speakerFrom: 'desk', speakerAck: 'refused', speakerAckBy: '' }
	b.socket.receive('STATE ' + JSON.stringify(refused) + '\n')
	assert.equal(b.ctx.variables.stage_speaker_from, 'desk')
	assert.equal(askFeedback(b, 'stage_speaker_ack_is', { ack: 'refused' }), true)
	// A desk before round 94 sends none of the three: empty, and the feedback lights for no word.
	const older = sampleState()
	delete older.stage.speakerFrom
	delete older.stage.speakerAck
	delete older.stage.speakerAckBy
	const old = await boot({ state: older })
	assert.equal(old.ctx.variables.stage_speaker_from, '')
	assert.equal(old.ctx.variables.stage_speaker_ack, '')
	assert.equal(old.ctx.variables.stage_speaker_ack_by, '')
	for (const ack of ['requested', 'accepted', 'sent', 'seen', 'done', 'refused', 'unconfirmed', 'not-sent']) assert.equal(askFeedback(old, 'stage_speaker_ack_is', { ack }), false)
})

test("round 94 — what the transport can do to the clip on air: pausable and stoppable read as variables and light a key by the clip's role; no clip and an older desk say so", async () => {
	// The fixture has no clip on air: nothing to pause, nothing to stop.
	const none = await boot()
	assert.equal(none.ctx.variables.video_pausable, 'no')
	assert.equal(none.ctx.variables.video_stoppable, 'no')
	assert.equal(askFeedback(none, 'video_can', { mode: 'PAUSE' }), false)
	const clip = { file: 'opener.mp4', role: 'playlist', tag: 'PLAYLIST', position: 62, length: 210, remaining: 148, positionText: '1:02', lengthText: '3:30', remainingText: '2:28', text: 'PLAYLIST opener.mp4 · 1:02 / 3:30 · 2:28 left', chip: 'VT 2:28', playing: true, ended: false, loops: false, out: false, call: '', key: 'vid:opener.mp4', positionMs: 62000, lengthMs: 210000, remainingMs: 148000, paused: false, rate: 1, seekable: true, seq: 3 }
	// A playlist item: both, since the playlist holds with it.
	const playlist = sampleState()
	playlist.video = { ...clip, pausable: true, stoppable: true }
	const b = await boot({ state: playlist })
	assert.equal(b.ctx.variables.video_pausable, 'yes')
	assert.equal(b.ctx.variables.video_stoppable, 'yes')
	assert.equal(askFeedback(b, 'video_can', { mode: 'PAUSE' }), true)
	assert.equal(askFeedback(b, 'video_can', { mode: 'STOP' }), true)
	// A stinger's clip: paused with its stinger, never stopped here — STINGER STOP is its stop.
	const stinger = JSON.parse(JSON.stringify(playlist))
	stinger.video = { ...clip, role: 'stinger', tag: 'STINGER CLIP', pausable: true, stoppable: false }
	b.socket.receive('STATE ' + JSON.stringify(stinger) + '\n')
	assert.equal(b.ctx.variables.video_pausable, 'yes')
	assert.equal(b.ctx.variables.video_stoppable, 'no')
	assert.equal(askFeedback(b, 'video_can', { mode: 'PAUSE' }), true)
	assert.equal(askFeedback(b, 'video_can', { mode: 'STOP' }), false)
	// A desk before round 94 says neither: empty, not a guess, and the key stays dark.
	const older = sampleState()
	older.video = { ...clip }
	const old = await boot({ state: older })
	assert.equal(old.ctx.variables.video_pausable, '')
	assert.equal(old.ctx.variables.video_stoppable, '')
	assert.equal(askFeedback(old, 'video_can', { mode: 'PAUSE' }), false)
})

test('a press is one line of the wire, spelt as docs/REMOTE.md has it', async () => {
	const b = await boot()
	const cases = [
		['go', {}, ['OUTPUTS ON']], ['blackout', { mode: 'TOGGLE' }, ['BLACKOUT TOGGLE']],
		['look_slot', { slot: 3 }, ['LOOK 3']], ['look_name', { name: 'Awards' }, ['LOOK Awards']], ['look_name', { name: '  ' }, []], ['look_bank', { n: 2 }, ['LOOK #2']],
		['cue_go', {}, ['CUE GO c2']], ['cue_bank', { k: 1, mode: 'GO' }, ['CUE GO c2']], ['cue_bank', { k: 2, mode: 'STANDBY' }, ['CUE STANDBY 01.030']], ['cue_bank', { k: 3, mode: 'GO' }, ['CUE STANDBY 01.040', 'CUE GO c4']], ['cue_bank', { k: 7, mode: 'GO' }, []],
		['cue_standby', { mode: 'NEXT', cue: '' }, ['CUE STANDBY NEXT']], ['cue_standby', { mode: 'NUMBER', cue: '01.040' }, ['CUE STANDBY 01.040']],
		['cue_hold', { mode: 'TOGGLE' }, ['CUE HOLD ON']], ['cue_arm', { mode: 'OFF' }, ['CUE ARM OFF']], ['stop_all', {}, ['STOPALL']],
		['plan', { mode: 'SHIFT', delta: '+2:00' }, ['PLAN SHIFT +2:00']], ['plan', { mode: 'RESUME', delta: '' }, ['PLAN RESUME']], ['plan', { mode: 'CATCHUP', delta: '' }, ['PLAN CATCHUP']],
		['countdown_follow', { mode: 'ON' }, ['COUNTDOWN FOLLOW ON']],
		['device_send', { device: '*', text: 'RELAY 1' }, ['DEVICE * RELAY 1']], ['device_send', { device: 'Companion', text: 'PAGE 3' }, ['DEVICE Companion PAGE 3']],
		['screen', { n: 2, mode: 'OFF' }, ['SCREEN 2 OFF']], ['screen_look', { n: 2, look: 'Sponsor' }, ['SCREEN 2 LOOK Sponsor']], ['screen_program', { n: 2 }, ['SCREEN 2 PROGRAM']], ['screen_take', { n: 2, mode: 'TAKE' }, ['SCREEN 2 TAKE']], ['screen_take', { n: 3, mode: 'CUT' }, ['SCREEN 3 CUT']],
		['screen_lock', { n: 1, mode: 'ON' }, ['LOCK 1 ON']], ['group', { letter: 'A', mode: 'ON' }, ['CANVAS A ON']],
		['fade', { dir: 'DOWN', secs: 2, target: '' }, ['FADE 2']], ['fade', { dir: 'UP', secs: 0, target: 'SCREEN 2' }, ['FADEUP SCREEN 2']], ['fade', { dir: 'DOWN', secs: 1.5, target: 'GROUP A' }, ['FADE 1.5 GROUP A']],
		['freeze', { mode: 'ON' }, ['FREEZE ON']], ['review', { mode: 'TOGGLE' }, ['REVIEW TOGGLE']], ['look_back', {}, ['LOOKBACK']],
		['audio', { mode: 'NEXT' }, ['AUDIO NEXT']], ['audio_item', { n: 2 }, ['AUDIO PLAY 2']], ['audio_name', { name: 'Intro' }, ['AUDIO PLAY Intro']], ['audio_level', { n: 80 }, ['AUDIO VOL 80']],
		['music', { mode: 'PAUSE' }, ['MUSIC PAUSE']], ['music_item', { n: 1 }, ['MUSIC PLAY 1']], ['music_level', { n: 50 }, ['MUSIC VOL 50']], ['tone', { mode: 'ON' }, ['TONE ON']], ['duck', { mode: 'TOGGLE' }, ['DUCK TOGGLE']],
		['stinger', { n: 1 }, ['STINGER 1']], ['vog', { n: 2 }, ['VOG 2']], ['sting_name', { name: 'Whoosh' }, ['STING Whoosh']], ['stinger_stop', {}, ['STINGER STOP']],
		['lower_third', { n: 1 }, ['LT 1']], ['lower_third_name', { name: 'Name strap' }, ['LT Name strap']], ['lower_third_off', {}, ['LT OFF']],
		['lower_third_person', { n: 2, design: '' }, ['PERSON 2']], ['lower_third_person', { n: 2, design: '1' }, ['LT 1 WITH 2']], ['lower_third_person_name', { name: 'Jane Doe', design: '' }, ['PERSON Jane Doe']],
		['lower_third_preview', { n: 1, person: '' }, ['LT PREVIEW 1']], ['lower_third_preview', { n: 0, person: '2' }, ['LT PREVIEW WITH 2']], ['lower_third_preview', { n: 1, person: 'Jane Doe' }, ['LT PREVIEW 1 WITH Jane Doe']],
		['lower_third_take', {}, ['LT TAKE']], ['lower_third_update', {}, ['LT UPDATE']], ['lower_third_swap', { title: 'Name strap', release: '2' }, ['LT SWAP Name strap WITH 2']], ['lower_third_swap', { title: 'Name strap', release: ' ' }, []], ['lower_third_preview_off', {}, ['LT PREVIEW OFF']],
		['web_action', { action: 'next', key: '', page: '' }, ['WEB KEY next']], ['web_action', { action: 'key', key: 'Ctrl+Shift+F5', page: 'slides' }, ['WEB KEY Ctrl+Shift+F5 ON slides']], ['web_action', { action: 'reload', key: '', page: '' }, ['WEB RELOAD']],
		['web_click', { x: 50, y: 50, page: '' }, ['WEB CLICK 50 50']], ['web_type', { text: 'hello' }, ['WEB TYPE hello']], ['web_open', { address: 'https://x.y', page: '' }, ['WEB OPEN https://x.y']],
		['deck_page', { mode: 'NEXT', n: 1 }, ['DECK NEXT']], ['deck_page', { mode: 'PAGE', n: 5 }, ['DECK PAGE 5']], ['video_end', { seconds: 10 }, ['VIDEO END 10']], ['video_restart', {}, ['VIDEO RESTART']], ['video_transport', { mode: 'PAUSE' }, ['VIDEO PAUSE']], ['video_transport', { mode: 'STOP' }, ['VIDEO STOP']], ['video_seek', { from: 'TOP', point: '1:23' }, ['VIDEO SEEK 1:23']], ['video_seek', { from: 'END', point: '5' }, ['VIDEO SEEK END 5']], ['video_seek', { from: 'TOP', point: 'soon' }, []],
		// A clip by its key (STATE videos[]): the key last on the line as it stands, spaces and all; empty is the clip on air; a line break is never sent.
		['video_transport', { mode: 'PAUSE', clip: 'vid:C:\\clips\\b roll.mp4' }, ['VIDEO PAUSE ON vid:C:\\clips\\b roll.mp4']], ['video_transport', { mode: 'STOP', clip: '  ' }, ['VIDEO STOP']],
		['video_end', { seconds: 5, clip: 'vid:a.mp4' }, ['VIDEO END 5 ON vid:a.mp4']], ['video_restart', { clip: 'vid:a.mp4' }, ['VIDEO RESTART ON vid:a.mp4']],
		['video_seek', { from: 'END', point: '5', clip: 'vid:a.mp4' }, ['VIDEO SEEK END 5 ON vid:a.mp4']], ['video_seek', { from: 'TOP', point: '83', clip: 'vid:a.mp4' }, ['VIDEO SEEK 83 ON vid:a.mp4']],
		['video_transport', { mode: 'PLAY', clip: 'vid:a.mp4\nBLACKOUT ON' }, []],
		['clock', { mode: 'SECONDS ON' }, ['CLOCK SECONDS ON']], ['message', { mode: 'SAY', text: 'Doors open at 7' }, ['MESSAGE Doors open at 7']], ['message', { mode: 'SAY', text: '' }, ['MESSAGE ON']], ['message', { mode: 'SCROLL ON', text: '' }, ['MESSAGE SCROLL ON']],
		['countdown', { mode: 'START', minutes: '5', time: '', label: '' }, ['COUNTDOWN START 5']], ['countdown', { mode: 'START', minutes: '', time: '', label: '' }, ['COUNTDOWN START']], ['countdown', { mode: 'TO', minutes: '', time: '19:30', label: '' }, ['COUNTDOWN TO 19:30']],
		['countdown', { mode: 'LABEL', minutes: '', time: '', label: 'DOORS IN' }, ['COUNTDOWN LABEL DOORS IN']], ['countdown', { mode: 'TOGGLE', minutes: '', time: '', label: '' }, ['COUNTDOWN TOGGLE']], ['countdown', { mode: 'STOP', minutes: '', time: '', label: '' }, ['COUNTDOWN STOP']],
		['logo', { mode: 'ON' }, ['LOGO ON']], ['pip', { mode: 'OFF' }, ['PIP OFF']], ['overlays_off', {}, ['OVERLAYS OFF']], ['pattern', { kind: 'LED wall' }, ['PATTERN LED wall']], ['section', { n: 2 }, ['SECTION 2']],
		['weather', { mode: 'TOMORROW' }, ['WEATHER TOMORROW']], ['stream', { mode: 'OFF' }, ['STREAM OFF']], ['schedule', { mode: 'ON' }, ['SCHEDULE ON']],
		['announce', { what: 'Closing time' }, ['ANNOUNCE Closing time']], ['announce_off', {}, ['ANNOUNCE OFF']], ['advert', { name: '2' }, ['ADVERT 2']], ['advert_off', {}, ['ADVERT OFF']],
		['presenter_next', {}, ['NEXT']], ['presenter_prev', {}, ['PREV']], ['identify', {}, ['IDENTIFY']],
		['stage_message', { channel: 'speaker', text: 'Wrap up' }, ['STAGE MESSAGE Wrap up']], ['stage_message', { channel: 'crew', text: 'Stand by' }, ['STAGE CREW Stand by']], ['stage_clear', {}, ['STAGE CLEAR']],
		['timer', { mode: 'TOGGLE', seconds: 60 }, ['TIMER PAUSE']], ['timer', { mode: 'ADD', seconds: 90 }, ['TIMER ADD 90']], ['timer', { mode: 'MINUS', seconds: 30 }, ['TIMER MINUS 30']], ['timer', { mode: 'FLASH', seconds: 60 }, ['TIMER FLASH']],
		['twin', { mode: 'TAKEOVER' }, ['TWIN TAKEOVER']], ['twin', { mode: 'TAKEOVER FORCE' }, ['TWIN TAKEOVER FORCE']], ['twin', { mode: 'STANDBY' }, ['TWIN STANDBY']], ['twin', { mode: 'TAKEBACK' }, ['TWIN TAKEBACK']],
		['showlock', { mode: 'ON' }, ['SHOWLOCK ON']],
		['arcade', { mode: 'START', game: 'pong', players: 2 }, ['ARCADE START pong 2']], ['arcade', { mode: 'NDI ON', game: '', players: 1 }, ['ARCADE NDI ON']], ['arcade_key', { pad: 1, button: 'A', how: 'TAP' }, ['ARCADE KEY 1 A TAP']],
		['play', { mode: 'NEXT', show: 'results' }, ['PLAY NEXT']], ['play', { mode: 'SHOW', show: 'leaderboard' }, ['PLAY SHOW leaderboard']], ['play', { mode: 'AUTO OFF', show: '' }, ['PLAY AUTO OFF']],
		['raw', { line: 'CALIBRATE STATUS' }, ['CALIBRATE STATUS']],
	]
	for (const [id, options, expected] of cases) {
		assert.deepEqual(pressAction(b, id, options), expected, `${id} ${JSON.stringify(options)}`)
	}
	// A paused timer resumes on the same key.
	b.socket.receive('STATE ' + JSON.stringify({ ...sampleState(), stage: { timer: { phase: 'paused', text: '1:35', colour: 'amber' } } }) + '\n')
	assert.deepEqual(pressAction(b, 'timer', { mode: 'TOGGLE', seconds: 60 }), ['TIMER RESUME'])
})

test('every line the module can send is in test/lines.txt — the file the desk parses', async () => {
	const lines = await allLines()
	const kept = readFileSync(new URL('./lines.txt', import.meta.url), 'utf8').split('\n').filter(Boolean)
	assert.deepEqual(lines, kept, 'run `npm run lines` and commit test/lines.txt')
	for (const line of lines) assert.ok(!/undefined|null|\[object/.test(line), line)
})

test('a dropped link clears every key, and an ERR line is kept as the last error', async () => {
	const b = await boot()
	assert.equal(b.ctx.variables.cue_standby_number, '01.020')
	b.socket.receive('ERR standby moved\n')
	assert.equal(b.ctx.variables.last_error, 'standby moved')
	const checks = b.ctx.checks
	b.socket.emit('status_change', InstanceStatus.Disconnected, 'gone')
	assert.equal(b.ctx.variables.cue_standby_number, '-')
	assert.equal(b.ctx.variables.node_1, '')
	assert.equal(b.inst.standbyId, '')
	assert.ok(b.ctx.checks > checks)
	// Half a line waits for the rest; a bad payload is let by.
	b.socket.receive('STATE {"cuestack":{"standby":{"nu')
	b.socket.receive('mber":"02.010"}}}\n')
	assert.equal(b.ctx.variables.cue_standby_number, '02.010')
	b.socket.receive('STATE not json\n')
	assert.equal(b.ctx.variables.cue_standby_number, '02.010')
})

test('the desk picked on the network wins over a typed address; nothing set is bad config', async () => {
	assert.deepEqual(connectionTarget({ desk: '10.0.0.12:9697', host: '1.2.3.4', port: 9700 }), { host: '10.0.0.12', port: 9697, discovered: true })
	assert.deepEqual(connectionTarget({ desk: null, host: '1.2.3.4', port: 9700 }), { host: '1.2.3.4', port: 9700, discovered: false })
	assert.deepEqual(connectionTarget({ desk: '', host: '1.2.3.4' }), { host: '1.2.3.4', port: 9697, discovered: false })
	assert.equal(connectionTarget({ desk: '', host: '' }), null)
	const b = await boot({ config: { desk: null, host: '' }, state: null })
	assert.ok(b.ctx.statuses.some((s) => s.status === InstanceStatus.BadConfig))
	const fields = configFields()
	assert.ok(fields.find((f) => f.id === 'host').isVisibleExpression.includes('$(options:desk)'))
})

test('the ticked groups shape the sections; the defaults leave out patterns and the install', async () => {
	const names = (b) => b.ctx.structure.map((s) => s.name)
	const d = await boot()
	assert.ok(names(d).includes('Stage'))
	assert.ok(names(d).includes('Nodes'))
	assert.ok(names(d).includes('Looks — this show'))
	assert.ok(!names(d).includes('Install'))
	assert.ok(!names(d).includes('Patterns — every kind'))
	const all = {}
	for (const g of GROUPS) all[`g_${g.id}`] = true
	const a = await boot({ config: { host: '10.0.0.5', port: 9697, ...all, g_stage: false } })
	assert.ok(names(a).includes('Install'))
	assert.ok(names(a).includes('Patterns — every kind'))
	assert.ok(!names(a).includes('Stage'))
	// The sections keep reading order, and an id is never in two.
	const ids = d.ctx.structure.flatMap((s) => s.definitions)
	assert.equal(new Set(ids).size, ids.length)
	assert.equal(names(d)[0], 'Cue stack')
})

test('the palette is one language: every state names a colour, and the light grounds take dark text', () => {
	for (const [kind, row] of Object.entries(STATES)) for (const state of Object.keys(row)) {
		const s = style(kind, state)
		assert.equal(typeof s.bgcolor, 'number')
		assert.ok(COLOURS[row[state]], `${kind}.${state} names ${row[state]}`)
	}
	assert.equal(style('look', 'preview').color, style('cue', 'hold').color, 'amber keys read in ink everywhere')
	assert.equal(style('look', 'air').bgcolor, (30 << 16) | (158 << 8) | 90)
})

test("round 66 — the God's Eye on the deck: the verbs spelt as the desk parses them, the worst light and the problems as feedbacks, the headline as variables, an Eye page", async () => {
	const b = await boot()
	assert.deepEqual(pressAction(b, 'eye_focus', { words: ' screen 2 ' }), ['EYE FOCUS screen 2'])
	assert.deepEqual(pressAction(b, 'eye_focus', { words: '' }), [])
	assert.deepEqual(pressAction(b, 'eye_next', {}), ['EYE NEXT'])
	assert.deepEqual(pressAction(b, 'eye_prev', {}), ['EYE PREV'])
	assert.deepEqual(pressAction(b, 'eye_lens', { lens: 'audio' }), ['EYE LENS audio'])
	assert.deepEqual(pressAction(b, 'eye_reset', {}), ['EYE RESET'])
	assert.equal(askFeedback(b, 'eye_worst', { light: 'red' }), true)
	assert.equal(askFeedback(b, 'eye_worst', { light: 'green' }), false)
	assert.equal(askFeedback(b, 'eye_problems', {}), true)
	const v = variableValues(sampleState())
	assert.match(v.eye_headline, /MISMATCH/)
	assert.equal(v.eye_worst, v.eye_headline)
	assert.equal(v.eye_problems, '2')
	assert.equal(v.eye_focus, '')
	const none = variableValues(emptyState())
	assert.equal(none.eye_headline, '')
	assert.equal(none.eye_problems, '0')
	const quiet = await boot({ state: emptyState() })
	assert.equal(askFeedback(quiet, 'eye_worst', { light: 'red' }), false)
	assert.equal(askFeedback(quiet, 'eye_problems', {}), false)
	assert.ok(b.ctx.presets.eye_headline, 'the Eye page has its headline key')
	assert.ok(Object.keys(b.ctx.presets).some((id) => id === 'eye_lens_problems'), 'a lens key per lens')
	assert.deepEqual(style('eye', 'red'), style('signal', 'mismatch'))
})

test('round 67 — the next take and the group on the deck: TAKE NEXT and SCREEN n GROUP spelt as the desk parses them, the one-shot and the group as feedbacks and variables, a Take page', async () => {
	const b = await boot()
	assert.deepEqual(pressAction(b, 'take_next', { kind: 'wipe left', ms: 800, sting: '' }), ['TAKE NEXT wipe left 800'])
	assert.deepEqual(pressAction(b, 'take_next', { kind: 'cut', ms: 800, sting: '' }), ['TAKE NEXT cut'])
	assert.deepEqual(pressAction(b, 'take_next', { kind: 'dissolve', ms: 0, sting: '' }), ['TAKE NEXT dissolve'])
	assert.deepEqual(pressAction(b, 'take_next', { kind: 'CLEAR', ms: 500, sting: 'x' }), ['TAKE NEXT CLEAR'])
	assert.deepEqual(pressAction(b, 'take_next', { kind: 'STING', ms: 0, sting: ' Whoosh ' }), ['TAKE NEXT STING Whoosh'])
	assert.deepEqual(pressAction(b, 'take_next', { kind: 'STING', ms: 0, sting: '' }), [])
	assert.deepEqual(pressAction(b, 'screen_group', { n: 2, group: 'confidence' }), ['SCREEN 2 GROUP confidence'])
	assert.equal(askFeedback(b, 'screen_group_is', { n: 2, group: 'info' }), true)
	assert.equal(askFeedback(b, 'screen_group_is', { n: 2, group: 'main' }), false)
	assert.equal(askFeedback(b, 'screen_ticked', { n: 1 }), true)
	assert.equal(askFeedback(b, 'screen_ticked', { n: 2 }), false)
	assert.equal(askFeedback(b, 'take_next_set', {}), true)
	assert.equal(askFeedback(b, 'take_next_sting', {}), true)
	const v = variableValues(sampleState())
	assert.equal(v.take_next, 'STING Whoosh')
	assert.equal(v.take_scope, 'every screen')
	assert.equal(v.take_words, '→ 1 · Main wall · 1 held (locked)')
	assert.equal(v.take_focused, '2 · Side')                                                  // round 81: the tile FOCUSED means
	assert.equal(v.take_groups, 'main, confidence')                                            // round 81: what TICKED GROUPS takes to
	assert.equal(v.screen_2_group, 'info')
	const none = variableValues(emptyState())
	assert.equal(none.take_next, '')
	assert.equal(none.take_words, '')
	assert.equal(none.take_focused, '')
	assert.equal(none.take_groups, '')
	const quiet = await boot({ state: emptyState() })
	assert.equal(askFeedback(quiet, 'take_next_set', {}), false)
	assert.equal(askFeedback(quiet, 'take_next_sting', {}), false)
	assert.ok(b.ctx.presets.take_plan, 'the Take page has the plan key')
	assert.ok(b.ctx.presets.take_next_cut && b.ctx.presets.take_next_sting_1, 'a key per way to arrive')
	assert.ok(b.ctx.presets.screen_2_group_conf, 'a group key per screen')
	assert.deepEqual(style('take', 'sting'), style('stinger', 'playing'))
})

test('round 89 — a private page on air reaches the deck by its host and its kept address, never its pass', async () => {
	const held = { ...sampleState(), web: { page: '10.0.0.5 (private address, kept)', url: 'kept://10.0.0.5:9924/q3x7m2k6p4ab', title: '', service: '', fps: 0, actions: [], player: null, arm: null, path: null } }
	const v = variableValues(held)
	assert.equal(v.web_page, '10.0.0.5 (private address, kept)')
	for (const [name, value] of Object.entries(v)) assert.ok(!String(value).includes('/w/'), `${name} carries a window's path`)
	const b = await boot({ state: held })
	assert.equal(askFeedback(b, 'web_on_air', { word: '' }), true)
	assert.equal(askFeedback(b, 'web_on_air', { word: '10.0.0.5' }), true)                   // a key lit by the page's host still lights
	assert.equal(askFeedback(b, 'web_on_air', { word: 'kept on another machine' }), false)
	const elsewhere = { ...held, web: { ...held.web, page: '10.0.0.5 (private address, kept on another machine)' } }
	assert.equal(askFeedback(await boot({ state: elsewhere }), 'web_on_air', { word: 'kept on another machine' }), true)   // a key can light for a page this desk cannot open
})

test("round 68 — the web page's picture on the deck: the frame path as variables, buffered and stalled as feedbacks, nothing for a page without one", async () => {
	const path = { words: 'smooth 2 (67 ms) · decode 6.2 ms · 30 → 30 fps', smoothing: 'smooth 2 (67 ms)', depth: 2, latencyMs: 66.7, jitterMs: 4.1, decodeMs: 6.2, deliveredFps: 30, presentedFps: 30, underruns: 1, dropped: 0, duplicates: 12, held: 2, poolStarved: 0, poolBytes: 58060800, capture: 'captured at 1280×720 · q60' }
	const smooth = { ...sampleState(), web: { page: 'Sponsor', url: 'https://www.youtube.com/embed/abc', title: 'Sponsor', service: 'YouTube', fps: 30, actions: [], player: null, arm: null, path } }
	const v = variableValues(smooth)
	assert.equal(v.web_path, path.words)
	assert.equal(v.web_smoothing, 'smooth 2 (67 ms)')
	assert.equal(v.web_latency, '67 ms')
	assert.equal(v.web_underruns, '1')
	assert.equal(v.web_capture, 'captured at 1280×720 · q60')
	const b = await boot({ state: smooth })
	assert.equal(askFeedback(b, 'web_smoothed', {}), true)
	assert.equal(askFeedback(b, 'web_stalled', {}), true)
	const live = { ...smooth, web: { ...smooth.web, path: { ...path, smoothing: 'low latency', depth: 0, latencyMs: 0, underruns: 0 } } }
	const q = await boot({ state: live })
	assert.equal(askFeedback(q, 'web_smoothed', {}), false)
	assert.equal(askFeedback(q, 'web_stalled', {}), false)
	assert.equal(variableValues(live).web_latency, '0 ms')
	const none = variableValues(emptyState())
	assert.equal(none.web_path, '')
	assert.equal(none.web_smoothing, '')
	assert.equal(none.web_latency, '')
	assert.equal(none.web_underruns, '0')
	assert.equal(none.web_capture, '')
	const quiet = await boot({ state: emptyState() })
	assert.equal(askFeedback(quiet, 'web_smoothed', {}), false)
	assert.equal(askFeedback(quiet, 'web_stalled', {}), false)
})

test("round 69 — the sound follows the picture on the deck: SCREEN n AUDIO and AUDIO FOLLOW spelt as the desk parses them, the follow and each screen's output as feedbacks and variables, a FOLLOW key", async () => {
	const b = await boot()
	assert.deepEqual(pressAction(b, 'screen_audio', { n: 2, output: ' Info HDMI ' }), ['SCREEN 2 AUDIO Info HDMI'])
	assert.deepEqual(pressAction(b, 'screen_audio', { n: 2, output: '' }), ['SCREEN 2 AUDIO OFF'])
	assert.deepEqual(pressAction(b, 'audio_follow', { mode: 'off' }), ['AUDIO FOLLOW OFF'])
	assert.deepEqual(pressAction(b, 'audio_follow', { mode: 'toggle' }), ['AUDIO FOLLOW TOGGLE'])
	assert.equal(askFeedback(b, 'audio_follow_on', {}), true)
	assert.equal(askFeedback(b, 'screen_sound_out', { n: 1 }), true)
	assert.equal(askFeedback(b, 'screen_sound_out', { n: 2 }), false)
	const v = variableValues(sampleState())
	assert.equal(v.audio_follow, 'ON')
	assert.equal(v.screen_1_audio, 'Main HDMI')
	assert.equal(v.screen_2_audio, '')
	assert.ok(v.audio_follow_words.startsWith('Sound follows the picture on 1 screen'))
	const none = variableValues(emptyState())
	assert.equal(none.audio_follow, 'off')
	assert.equal(none.audio_follow_words, '')
	assert.equal(none.screen_1_audio, '')
	const quiet = await boot({ state: emptyState() })
	assert.equal(askFeedback(quiet, 'audio_follow_on', {}), false)
	assert.equal(askFeedback(quiet, 'screen_sound_out', { n: 1 }), false)
	assert.ok(b.ctx.presets.audio_follow, 'the Audio page has the FOLLOW key')
	assert.deepEqual(style('audio', 'follow'), style('overlay', 'on'))
	assert.deepEqual(style('screen', 'sound'), style('audio', 'playing'))
})

const tick = () => new Promise((resolve) => setImmediate(resolve))

test('round 74 — the Navigator on the deck: every line matched to its reply, NAV asked on connect, the rails and pages laid on the keys and turned into presets, a page asked of the desk and laid out, the deck saying where it is', async () => {
	const b = await boot()
	// HELLO and NAV go out on connect; the desk answers every line in order, and the FIFO hands each reply to the line that asked.
	assert.deepEqual(b.lines().slice(0, 2), [`HELLO FOH deck module=${MODULE_VERSION}`, 'NAV'])
	assert.equal(b.ctx.variables.nav_level, 'rails')
	assert.equal(b.ctx.variables.nav_slot_1, 'SHOW') // the built-in rails until the desk answers
	const navReply = { rails: [{ id: 'Plan', label: 'PLAN', hue: '#6E9BFF', pages: ['Cues', 'Looks'] }], pages: [{ header: 'Cues', rail: 'Plan', hue: '#6E9BFF', settings: true }, { header: 'Looks', rail: 'Plan', hue: '#6E9BFF', settings: false }], desk: { page: 'Cues', rail: 'PLAN', run: false } }
	b.socket.receive('OK\nOK ' + JSON.stringify(navReply) + '\n') // HELLO's reply, then NAV's
	await tick()
	assert.equal(b.lines().at(-1), 'NAV DECK RAILS') // the deck says where it is as soon as it knows the desk's table
	b.socket.receive('OK at RAILS\n')
	assert.deepEqual(b.inst.navInfo.rails.map((r) => r.label), ['PLAN'])
	assert.equal(b.ctx.variables.nav_slot_1, 'PLAN') // the desk's own table replaced the built-in one
	assert.ok(b.ctx.presets.nav_rail_Plan, 'a rail key from the desk\'s table')
	assert.ok(b.ctx.presets.nav_page_Looks, 'a page key from the desk\'s table')
	assert.ok(!b.ctx.presets.nav_page_Panel, 'no key for a page the desk did not list')
	assert.equal(b.ctx.presets.nav_page_Looks.style.bgcolor, 0x6e9bff)
	// A rail's pages on the keys, and the deck tells the desk where it is (the desk answers every line, in order).
	assert.deepEqual(pressAction(b, 'nav_rail', { rail: 'PLAN' }), ['NAV DECK PLAN'])
	b.socket.receive('OK at PLAN\n')
	assert.deepEqual([b.ctx.variables.nav_slot_1, b.ctx.variables.nav_slot_2, b.ctx.variables.nav_slot_3], ['Cues', 'Looks', ''])
	assert.equal(askFeedback(b, 'nav_slot_on', { n: 1 }), true) // the desk is on Cues
	assert.equal(askFeedback(b, 'nav_slot_empty', { n: 3 }), true)
	assert.equal(askFeedback(b, 'nav_level_is', { level: 'pages' }), true)
	// A page asks the desk for its menu; the reply lays the keys out with tones and ticks; the desk hears where the deck is.
	assert.deepEqual(pressAction(b, 'nav_page', { page: 'Looks' }), ['MENU PAGE Looks'])
	const looks = { kind: 'page', subject: 'Looks', title: 'LOOKS', subtitle: '', tone: 'go', hue: '', groups: [
		{ heading: 'LOOKS', tone: 'live', note: '', entries: [
			{ id: 'look:L1', text: 'Walk-in', detail: '', scope: 'live', tone: 'live', wire: 'LOOK Walk-in', menu: 'LOOK Walk-in', takesText: false, because: '', on: true, enabled: true, page: '', item: '', question: '', children: [] },
			{ id: 'look:L2', text: 'Keynote', detail: '', scope: 'live', tone: 'live', wire: 'LOOK Keynote', menu: 'LOOK Keynote', takesText: false, because: '', on: false, enabled: true, page: '', item: '', question: '', children: [] },
		] },
		{ heading: 'BUILD', tone: 'stack', note: '', entries: [{ id: 'build.look.save', text: 'Save the preview as a look…', detail: 'A name', scope: 'stack', tone: 'stack', wire: 'LOOK SAVE *', menu: '', takesText: true, because: '', on: false, enabled: true, page: '', item: '', question: '', children: [] }] },
	] }
	b.socket.receive('OK ' + JSON.stringify(looks) + '\n')
	await tick()
	b.socket.receive('OK at PLAN › Looks\n')
	assert.equal(b.ctx.variables.nav_level, 'page')
	assert.equal(b.ctx.variables.nav_title, 'LOOKS')
	assert.equal(b.ctx.variables.nav_where, 'PLAN › Looks')
	assert.equal(b.ctx.variables.nav_slot_1, 'Walk-in')
	assert.equal(b.ctx.variables.nav_slot_3, 'Save the preview as a look… …')
	assert.equal(b.lines().at(-1), 'NAV DECK PLAN › Looks')
	assert.equal(askFeedback(b, 'nav_slot_on', { n: 1 }), true)
	assert.equal(askFeedback(b, 'nav_slot_tone_is', { n: 1, tone: 'live' }), true)
	assert.equal(askFeedback(b, 'nav_slot_tone_is', { n: 3, tone: 'stack' }), true)
	// In MENU mode a look's key asks for the look's own menu; in RUN mode it fires the line and the page is asked again.
	assert.deepEqual(pressAction(b, 'nav_slot', { n: 1 }), ['MENU LOOK Walk-in'])
	b.socket.receive('ERR no look\n') // refused: the keys stay on the page
	await tick()
	assert.equal(b.ctx.variables.nav_level, 'page')
	pressAction(b, 'nav_mode', { mode: 'RUN' })
	assert.equal(b.ctx.variables.nav_mode, 'RUN')
	assert.equal(askFeedback(b, 'nav_mode_run', {}), true)
	assert.deepEqual(pressAction(b, 'nav_slot', { n: 2 }), ['LOOK Keynote'])
	b.socket.receive('OK\n')
	await tick()
	assert.equal(b.lines().at(-1), 'MENU PAGE Looks')
	b.socket.receive('OK ' + JSON.stringify(looks) + '\n')
	await tick()
	// A text-taking key: the words first, then the line with them, and the desk's answer on the title key.
	assert.deepEqual(pressAction(b, 'nav_slot', { n: 3 }), [])
	assert.equal(b.ctx.variables.nav_reply, 'Type the words first (NAV TEXT)')
	pressAction(b, 'nav_text', { words: 'Doors' })
	assert.deepEqual(pressAction(b, 'nav_slot', { n: 3 }), ['LOOK SAVE Doors'])
	b.socket.receive("OK Look 'Doors' saved from the preview — 3 in the show.\n")
	await tick()
	assert.match(b.ctx.variables.nav_reply, /Doors/)
	b.socket.receive('OK ' + JSON.stringify(looks) + '\n') // the page asked again after the save
	await tick()
	// The desk's own pages from a plain key, spelt as the desk parses them.
	assert.deepEqual(pressAction(b, 'nav_desk', { mode: 'SETTINGS TOGGLE' }), ['NAV SETTINGS TOGGLE'])
	assert.deepEqual(pressAction(b, 'nav_desk', { mode: 'HOME' }), ['NAV HOME'])
	assert.deepEqual(pressAction(b, 'nav_desk_page', { page: 'Cues', item: '03.020' }), ['NAV Cues 03.020'])
	assert.deepEqual(pressAction(b, 'nav_desk_page', { page: ' Looks ', item: '' }), ['NAV Looks'])
	// Where the desk is, from STATE: variables and feedbacks.
	const v = variableValues(sampleState())
	assert.equal(v.desk_page, 'Cues')
	assert.equal(v.desk_rail, 'PLAN')
	assert.equal(v.desk_settings, 'SELECTED CUE · 01.020 Keynote')
	assert.equal(v.desk_back, 'Panel')
	assert.equal(v.desk_decks, 'FOH deck — PLAN › Cues') // the app link at level 1 in the same rows is never a deck
	assert.equal(v.desk_app_links, 'Stagewatch Hall A ✓ key drive')
	// An app link that ended, and rows from a desk before the field, read as before: no level is a deck, an ended link is no app link.
	const older = variableValues({ ...sampleState(), decks: [{ name: 'Old deck', where: '' }, { name: 'Gone', level: 1, ended: true, mark: '○', verified: 'key', scope: 'follow' }] })
	assert.equal(older.desk_decks, 'Old deck')
	assert.equal(older.desk_app_links, '')
	// A link the desk has told its last word (told, closing until its connection ends) is no open app link either.
	const told = variableValues({ ...sampleState(), decks: [{ name: 'Closing', level: 1, ended: false, mark: '✓', verified: 'key', scope: 'post', told: true }] })
	assert.equal(told.desk_app_links, '')
	assert.equal(v.audio_level, '100')
	assert.equal(askFeedback(b, 'nav_page_is', { page: 'cues' }), true)
	assert.equal(askFeedback(b, 'nav_rail_is', { rail: 'PLAN' }), true)
	assert.equal(askFeedback(b, 'nav_settings_open', {}), true)
	// The Navigator's keys are presets, all 24 slots and the eight around them.
	for (let n = 1; n <= NAV_SLOTS; n++) assert.ok(b.ctx.presets[`nav_slot_${n}`], `slot ${n}`)
	for (const id of ['nav_home', 'nav_back', 'nav_prev', 'nav_next', 'nav_mode', 'nav_follow', 'nav_settings', 'nav_title']) assert.ok(b.ctx.presets[id], id)
})

test('round 74 — the recorder and learn: RECORD ON / OFF as Companion opens and closes its recorder, every ACTION line into the button being recorded, a raw key learning its line from the desk\'s next action; the knobs step the levels from where the desk has them', async () => {
	const b = await boot()
	b.inst.handleStartStopRecordActions(true)
	assert.equal(b.lines().at(-1), 'RECORD ON')
	assert.equal(askFeedback(b, 'nav_recording', {}), true)
	b.socket.receive('OK recording\nACTION LOOK Walk-in\nACTION CUE HOLD ON\n')
	await tick()
	assert.deepEqual(b.ctx.recorded.map((r) => [r.actionId, r.options.line, r.uniquenessId]), [['raw', 'LOOK Walk-in', 'LOOK Walk-in'], ['raw', 'CUE HOLD ON', 'CUE HOLD ON']])
	assert.equal(b.ctx.variables.last_action, 'CUE HOLD ON')
	b.inst.handleStartStopRecordActions(false)
	assert.equal(b.lines().at(-1), 'RECORD OFF')
	assert.equal(askFeedback(b, 'nav_recording', {}), false)
	b.socket.receive('ACTION LOOK Keynote\n') // not recording: nothing goes into a button
	await tick()
	assert.equal(b.ctx.recorded.length, 2)
	// LEARN on a raw key: the desk records for the moment, the next action is the key's line, and the recording stops again.
	const before = b.lines().length
	const learned = b.ctx.actions.raw.learn({ id: 'a', controlId: 'c', actionId: 'raw', options: { line: 'PING' } }, { signal: new AbortController().signal })
	assert.equal(b.lines().at(-1), 'RECORD ON')
	b.socket.receive('ACTION STING Whoosh\n')
	assert.deepEqual(await learned, { line: 'STING Whoosh' })
	assert.deepEqual(b.lines().slice(before), ['RECORD ON', 'RECORD OFF'])
	// An abandoned learn stops the recording too and learns nothing.
	const abort = new AbortController()
	const abandoned = b.ctx.actions.raw.learn({ id: 'a', controlId: 'c', actionId: 'raw', options: { line: 'PING' } }, { signal: abort.signal })
	abort.abort()
	assert.equal(await abandoned, undefined)
	assert.equal(b.lines().at(-1), 'RECORD OFF')
	// The knobs: a step from the level the desk reports, clamped to the verb's range.
	assert.deepEqual(pressAction(b, 'audio_level_step', { delta: 5 }), ['AUDIO VOL 105'])
	assert.deepEqual(pressAction(b, 'audio_level_step', { delta: 50 }), ['AUDIO VOL 125'])
	assert.deepEqual(pressAction(b, 'music_level_step', { delta: -5 }), ['MUSIC VOL 55'])
	assert.deepEqual(pressAction(b, 'music_level_step', { delta: 50 }), ['MUSIC VOL 100'])
	assert.ok(b.ctx.presets.audio_level_knob.steps[0].rotate_left, 'the knob preset turns')
	assert.equal(b.ctx.presets.audio_level_knob.steps[0].rotate_right[0].actionId, 'audio_level_step')
	// A dropped link rejects what was waiting and forgets where the deck was.
	pressAction(b, 'nav_page', { page: 'Looks' })
	b.socket.emit('status_change', InstanceStatus.Disconnected, 'gone')
	await tick()
	assert.equal(b.inst.pending.length, 0)
})

test('round 80 — a desk that speaks a newer descriptor than the module knows is said on the connection, and the keys keep working', async () => {
	const b = await boot()
	const navReply = { protocol: 2, rails: [{ id: 'Plan', label: 'PLAN', hue: '#6E9BFF', pages: ['Cues', 'Looks'] }], pages: [{ header: 'Cues', rail: 'Plan', hue: '#6E9BFF', settings: true }, { header: 'Looks', rail: 'Plan', hue: '#6E9BFF', settings: false }], desk: { page: 'Cues', rail: 'PLAN', run: false } }
	b.socket.receive('OK\nOK ' + JSON.stringify(navReply) + '\n') // HELLO's reply, then NAV's
	await tick()
	assert.equal(b.ctx.variables.desk_protocol, '2')
	const last = b.ctx.statuses[b.ctx.statuses.length - 1]
	assert.equal(last.status, InstanceStatus.UnknownWarning)
	assert.match(last.message, /protocol 2/)
	assert.match(last.message, /knows 1/)
	assert.equal(b.ctx.variables.nav_slot_1, 'PLAN') // the table was still learned: the deck works on what it understands
})

test('round 80 — a desk on the descriptor the module knows raises no warning and the version is a variable', async () => {
	const b = await boot()
	const navReply = { protocol: 1, rails: [{ id: 'Plan', label: 'PLAN', hue: '#6E9BFF', pages: ['Cues'] }], pages: [{ header: 'Cues', rail: 'Plan', hue: '#6E9BFF', settings: true }], desk: { page: 'Cues', rail: 'PLAN', run: false } }
	b.socket.receive('OK\nOK ' + JSON.stringify(navReply) + '\n')
	await tick()
	assert.equal(b.ctx.variables.desk_protocol, '1')
	assert.ok(!b.ctx.statuses.some((s) => s.status === InstanceStatus.UnknownWarning))
})

test('round 87 — the show network and the Stagewatch link read as variables, and an older desk without the row reads the rest values', async () => {
	const b = await boot()
	const s = { ...JSON.parse(JSON.stringify(b.inst.state)), stage: { ...(b.inst.state.stage ?? {}), follows: 'Hall A' }, bus: { heard: 2, apps: [], stagewatch: { on: true, state: 'live', name: 'Hall A', headline: 'Keynote — 12:30 left', light: 'amber' } } }
	b.socket.receive('STATE ' + JSON.stringify(s) + '\n')
	assert.equal(b.ctx.variables.showbus_heard, '2')
	assert.equal(b.ctx.variables.stagewatch_state, 'live')
	assert.equal(b.ctx.variables.stagewatch_name, 'Hall A')
	assert.equal(b.ctx.variables.stagewatch_headline, 'Keynote — 12:30 left')
	assert.equal(b.ctx.variables.stagewatch_light, 'amber')
	assert.equal(b.ctx.variables.stage_follows, 'Hall A')
	const older = sampleState()
	delete older.bus // a desk from before round 87 sends no show network row
	const old = await boot({ state: older })
	assert.equal(old.ctx.variables.stagewatch_state, 'off')
	assert.equal(old.ctx.variables.showbus_heard, '0')
	assert.equal(old.ctx.variables.stagewatch_stuck, 'no')
	assert.ok(old.ctx.variableDefs.stagewatch_headline, 'defined for the host')
})

test('round 93 — the Stagewatch link\'s own record: its state, light and flags read as variables, its light as a feedback; a desk without the record reads empty', async () => {
	const b = await boot()
	// The desk's own fixture: a level-0 link, live and flagged legacy (Show Bus 1.3 §13.16.2), amber — the row's light amber with it.
	assert.equal(b.ctx.variables.stagewatch_link_state, 'live')
	assert.equal(b.ctx.variables.stagewatch_link_light, 'amber')
	assert.equal(b.ctx.variables.stagewatch_link_flags, 'legacy')
	assert.equal(b.ctx.variables.stagewatch_light, 'amber')
	for (const id of ['stagewatch_link_state', 'stagewatch_link_light', 'stagewatch_link_flags']) assert.ok(b.ctx.variableDefs[id], id + ' defined for the host')
	assert.equal(askFeedback(b, 'stagewatch_link_light_is', { light: 'amber' }), true)
	assert.equal(askFeedback(b, 'stagewatch_link_light_is', { light: 'red' }), false)
	assert.deepEqual(b.ctx.feedbacks.stagewatch_link_light_is.defaultStyle, style('link', 'red'))
	// The key held back for a person's Trust: the record says so in its flags.
	const s = sampleState()
	s.bus.stagewatch.link = { ...s.bus.stagewatch.link, flags: ['first', 'keyless', 'legacy'] }
	b.socket.receive('STATE ' + JSON.stringify(s) + '\n')
	assert.equal(b.ctx.variables.stagewatch_link_flags, 'first, keyless, legacy')
	// Held by a refused key while the show needs it: the record red — its feedback lights red though the app's own light reads amber.
	s.bus.stagewatch = { ...s.bus.stagewatch, light: 'amber', link: { ...s.bus.stagewatch.link, state: 'held', refusal: 'key', flags: [], light: 'red', mark: '✕' } }
	b.socket.receive('STATE ' + JSON.stringify(s) + '\n')
	assert.equal(b.ctx.variables.stagewatch_link_state, 'held')
	assert.equal(b.ctx.variables.stagewatch_link_light, 'red')
	assert.equal(b.ctx.variables.stagewatch_link_flags, '')
	assert.equal(b.ctx.variables.stagewatch_light, 'amber')
	assert.equal(askFeedback(b, 'stagewatch_link_light_is', { light: 'red' }), true)
	// A desk before round 93 sends no record: state, light and flags read empty — nothing said of a link the desk did not describe —
	// and the feedback lights for no light; a record with fields of the wrong shape reads empty too.
	const older = sampleState()
	delete older.bus.stagewatch.link
	const old = await boot({ state: older })
	assert.equal(old.ctx.variables.stagewatch_link_state, '')
	assert.equal(old.ctx.variables.stagewatch_link_light, '')
	assert.equal(old.ctx.variables.stagewatch_link_flags, '')
	for (const light of ['red', 'amber', 'green', 'grey']) assert.equal(askFeedback(old, 'stagewatch_link_light_is', { light }), false)
	const odd = sampleState()
	odd.bus.stagewatch.link = { state: 7, light: null, flags: 'legacy' }
	const strange = await boot({ state: odd })
	assert.equal(strange.ctx.variables.stagewatch_link_state, '')
	assert.equal(strange.ctx.variables.stagewatch_link_light, '')
	assert.equal(strange.ctx.variables.stagewatch_link_flags, '')
})

test('round 89 — a stuck Stagewatch: the variable says yes and the red feedback lights, while the link reads live; its next frame puts both back', async () => {
	const b = await boot()
	// The desk's own fixture: the link live, its show running.
	assert.equal(b.ctx.variables.stagewatch_state, 'live')
	assert.equal(b.ctx.variables.stagewatch_stuck, 'no')
	assert.equal(askFeedback(b, 'stagewatch_stuck', {}), false)
	assert.ok(b.ctx.variableDefs.stagewatch_stuck, 'defined for the host')
	// The stuck beat lands on the desk: STATE's row says stuck, the link still live and amber, no time in it.
	const s = sampleState()
	s.bus.stagewatch = { ...s.bus.stagewatch, following: true, text: '', light: 'amber', headline: 'says its show is stuck — no time shown', stuck: true }
	b.socket.receive('STATE ' + JSON.stringify(s) + '\n')
	assert.equal(b.ctx.variables.stagewatch_stuck, 'yes')
	assert.equal(b.ctx.variables.stagewatch_state, 'live')
	assert.equal(b.ctx.variables.stagewatch_light, 'amber')
	assert.equal(askFeedback(b, 'stagewatch_stuck', {}), true)
	assert.deepEqual(b.ctx.feedbacks.stagewatch_stuck.defaultStyle, style('stage', 'red'))
	// Its next state frame: the mark clears.
	b.socket.receive('STATE ' + JSON.stringify(sampleState()) + '\n')
	assert.equal(b.ctx.variables.stagewatch_stuck, 'no')
	assert.equal(askFeedback(b, 'stagewatch_stuck', {}), false)
})

test("round 91 — what the linked Stagewatch made of the desk's key reads as a variable, as STATE's row says it, and an older desk reads empty", async () => {
	const b = await boot()
	// The desk's own fixture: Stagewatch's verdict on the node link took the key.
	assert.equal(b.ctx.variables.stagewatch_key, 'key')
	assert.ok(b.ctx.variableDefs.stagewatch_key, 'defined for the host')
	// The key revoked on the Stagewatch: its verdict says refused, the row amber, the link still live on the public frame.
	const s = sampleState()
	s.bus.stagewatch = { ...s.bus.stagewatch, light: 'amber', key: 'refused' }
	b.socket.receive('STATE ' + JSON.stringify(s) + '\n')
	assert.equal(b.ctx.variables.stagewatch_key, 'refused')
	assert.equal(b.ctx.variables.stagewatch_state, 'live')
	assert.equal(b.ctx.variables.stagewatch_light, 'amber')
	// Rebound to this desk on the Stagewatch: a fresh verdict, and the variable follows it.
	s.bus.stagewatch = { ...s.bus.stagewatch, light: 'green', key: 'key' }
	b.socket.receive('STATE ' + JSON.stringify(s) + '\n')
	assert.equal(b.ctx.variables.stagewatch_key, 'key')
	// A desk from before round 91 sends no such field.
	const older = sampleState()
	delete older.bus.stagewatch.key
	const old = await boot({ state: older })
	assert.equal(old.ctx.variables.stagewatch_key, '')
})

test("G34, Show Bus 1.3 §13.16.6 — the Stagewatch link's verbs on keys: LINK, FOLLOW, FLOOR LOWER and RELEASE; no action trusts, accepts or carries the key", async () => {
	const b = await boot()
	assert.deepEqual(pressAction(b, 'stagewatch_link', { to: 'AUTO', host: '', node: '' }), ['STAGEWATCH LINK AUTO'])
	assert.deepEqual(pressAction(b, 'stagewatch_link', { to: 'OFF', host: '', node: '' }), ['STAGEWATCH LINK OFF'])
	assert.deepEqual(pressAction(b, 'stagewatch_link', { to: 'AGAIN', host: '', node: '' }), ['STAGEWATCH LINK AGAIN'])
	assert.deepEqual(pressAction(b, 'stagewatch_link', { to: 'HOST', host: ' 10.0.0.9:9924 ', node: '' }), ['STAGEWATCH LINK 10.0.0.9:9924'])
	assert.deepEqual(pressAction(b, 'stagewatch_link', { to: 'ID', host: '', node: 'id:a1b2c3d4' }), ['STAGEWATCH LINK id:a1b2c3d4'])
	// Nothing typed, two words, or an id the show network cannot name: nothing goes — the desk would refuse it anyway.
	assert.deepEqual(pressAction(b, 'stagewatch_link', { to: 'HOST', host: '  ', node: '' }), [])
	assert.deepEqual(pressAction(b, 'stagewatch_link', { to: 'HOST', host: '10.0.0.9 10.0.0.8', node: '' }), [])
	assert.deepEqual(pressAction(b, 'stagewatch_link', { to: 'ID', host: '', node: 'ab' }), [])
	assert.deepEqual(pressAction(b, 'stagewatch_follow', { mode: 'OFF' }), ['STAGEWATCH FOLLOW OFF'])
	assert.deepEqual(pressAction(b, 'stagewatch_floor', {}), ['STAGEWATCH FLOOR LOWER'])
	assert.deepEqual(pressAction(b, 'stagewatch_release', {}), ['STAGEWATCH RELEASE'])
	// TRUST and ACCEPT are a person's choice on the desk, beside the fingerprint, and the key is typed there: no key says them.
	const lines = await allLines()
	assert.ok(lines.includes('STAGEWATCH LINK id:a1b2c3d4'))
	for (const line of lines) assert.doesNotMatch(line, /^STAGEWATCH\s+(TRUST|ACCEPT|KEY)\b/i, line)
	for (const id of Object.keys(b.ctx.actions)) assert.doesNotMatch(id, /trust|accept/i, id)
})

test('G34 — whether the stage follows the linked Stagewatch and a changed certificate waiting for ACCEPT read as variables; an older desk reads empty', async () => {
	const b = await boot()
	assert.equal(b.ctx.variables.stagewatch_follow, 'on')
	assert.equal(b.ctx.variables.stagewatch_pending, '')
	for (const id of ['stagewatch_follow', 'stagewatch_pending']) assert.ok(b.ctx.variableDefs[id], id + ' defined for the host')
	const s = sampleState()
	s.bus.stagewatch = { ...s.bus.stagewatch, follow: false, pending: '8e8b c45b b14f 9c74' }
	b.socket.receive('STATE ' + JSON.stringify(s) + '\n')
	assert.equal(b.ctx.variables.stagewatch_follow, 'off')
	assert.equal(b.ctx.variables.stagewatch_pending, '8e8b c45b b14f 9c74')
	const older = sampleState()
	delete older.bus.stagewatch.follow
	delete older.bus.stagewatch.pending
	const old = await boot({ state: older })
	assert.equal(old.ctx.variables.stagewatch_follow, '')
	assert.equal(old.ctx.variables.stagewatch_pending, '')
})

test('round 96 — a Stagewatch window granted to the desk: staged on a PVW or live once ready, asked for by name, and read from STATE without its address', async () => {
	const b = await boot()
	assert.deepEqual(pressAction(b, 'screen_window', { n: 2, how: 'PVW', window: ' lobby ' }), ['SCREEN 2 PVW WINDOW lobby'])
	assert.deepEqual(pressAction(b, 'screen_window', { n: 2, how: 'LIVE', window: 'lobby' }), ['SCREEN 2 WINDOW lobby'])
	assert.deepEqual(pressAction(b, 'screen_window', { n: 2, how: 'LIVE', window: '  ' }), [])
	assert.deepEqual(pressAction(b, 'nodes_ask_window', { window: 'lobby' }), ['NODES ASK WINDOW lobby'])
	assert.deepEqual(pressAction(b, 'nodes_ask_window', { window: '' }), [])
	// The fixture is the desk's STATE (DeckStateAppTests holds its keys): the window by name, where the air shows it, ready.
	assert.equal(b.ctx.variables.stagewatch_windows, 'lobby — on air 2 (ready)')
	assert.ok(b.ctx.variableDefs.stagewatch_windows, 'stagewatch_windows defined for the host')
	const s = sampleState()
	s.bus.stagewatch.windows = [
		{ window: 'wk3m9x2', name: 'lobby', how: 'page', held: 'stagewatch://3f9c2a1b7d0e/wk3m9x2', granted: true, cannot: '', link: 'tls', ready: false, why: 'its page is still loading', shown: 'in the preview — not on air', screens: [], staged: ['2'] },
	]
	b.socket.receive('STATE ' + JSON.stringify(s) + '\n')
	assert.equal(b.ctx.variables.stagewatch_windows, 'lobby — in the preview — not on air (not ready: its page is still loading)')
	assert.doesNotMatch(b.ctx.variables.stagewatch_windows, /\/w\/|https?:/)
	const older = sampleState()
	delete older.bus.stagewatch.windows
	const old = await boot({ state: older })
	assert.equal(old.ctx.variables.stagewatch_windows, '')
	// The stage-then-take preset is the two presses the desk asks for.
	const preset = b.ctx.presets.stagewatch_window_stage_take
	assert.ok(preset, 'the stage-then-take preset')
	assert.deepEqual(preset.steps.map((st) => st.down[0].actionId), ['screen_window', 'screen_take'])
})

test("a 'this show' key that prints a person's name sends that person's word, wherever they stand in the list, and never a place", async () => {
	const show = (people) => ({ ...sampleState(), people })
	const press = (b, preset) => preset.steps[0].down.flatMap((a) => pressAction(b, a.actionId, a.options))
	const kim = { name: 'Kim Lee', role: 'Chair', word: 'Kim Lee' }
	const b = await boot({ state: show([{ n: 1, name: 'Zoe Hart', role: '', word: 'Zoe Hart' }, { n: 2, ...kim }]) })
	const keyOf = (name) => Object.entries(b.ctx.presets).filter(([id]) => id.startsWith('show_person_')).map(([, p]) => p).filter((p) => p.style.text.split('\n')[0] === name)
	const dragged = keyOf('Kim Lee')[0]
	assert.deepEqual(press(b, dragged), ['PERSON Kim Lee'])
	// somebody is put in above: the key dragged before it and the one built after it both call Kim Lee
	b.socket.receive('STATE ' + JSON.stringify(show([{ n: 1, name: 'New Guy', role: '', word: 'New Guy' }, { n: 2, name: 'Zoe Hart', role: '', word: 'Zoe Hart' }, { n: 3, ...kim }])) + '\n')
	assert.deepEqual(press(b, dragged), ['PERSON Kim Lee'])
	assert.deepEqual(press(b, keyOf('Zoe Hart')[0]), ['PERSON Zoe Hart'])
	// two of one name: each key has the word the desk gives for one of them, and prints the role that tells them apart
	b.socket.receive('STATE ' + JSON.stringify(show([{ n: 1, ...kim, word: 'a1b2' }, { n: 2, name: 'Kim Lee', role: 'Guest', word: 'c3d4' }])) + '\n')
	assert.deepEqual(keyOf('Kim Lee').map((p) => [p.style.text, press(b, p)]), [['Kim Lee\nChair', ['PERSON a1b2']], ['Kim Lee\nGuest', ['PERSON c3d4']]])
	// the word alone moves when one of them leaves: the keys are built again
	b.socket.receive('STATE ' + JSON.stringify(show([{ n: 1, ...kim, word: 'a1b2' }])) + '\n')
	assert.deepEqual(press(b, keyOf('Kim Lee')[0]), ['PERSON a1b2'])
	b.socket.receive('STATE ' + JSON.stringify(show([{ n: 1, ...kim }])) + '\n')
	assert.deepEqual(press(b, keyOf('Kim Lee')[0]), ['PERSON Kim Lee'])
})

test('where the lower third on screen sits is a variable: the desk\'s sentence, and empty with none, with nothing on air and from an older desk', () => {
	const words = "'Name strap' has no tall layout: on 2 · Lobby (1080x1920) it draws the main one, which runs 733 px past the side."
	assert.equal(variableValues(sampleState()).lower_third_note, words)
	assert.equal(variableValues({ ...sampleState(), lowerThirdNote: '' }).lower_third_note, '')
	const { lowerThirdNote: _, ...older } = sampleState()
	assert.equal(variableValues(older).lower_third_note, '')
	assert.equal(variableValues(emptyState()).lower_third_note, '')
	assert.ok('lower_third_note' in variableDefinitions(), 'it is defined')
})

test('another release of a title goes in its place from a key: the choices are the show\'s own, the key lights for the release that is in place, and dims while a swap would be refused', async () => {
	const show = (lowerThirds, on = '') => ({ ...sampleState(), lowerThirds, lowerThird: on })
	const one = { n: 1, name: 'Clean', package: 'Opening', release: 1, swaps: ['3'] }
	const drawn = { n: 2, name: 'Neon' }
	const three = { n: 3, name: 'Clean 2', package: 'Opening', release: 3, swaps: ['1'] }
	const b = await boot({ state: show([one, drawn, three]) })
	const choices = () => b.ctx.actions.lower_third_swap.options.map((o) => o.choices.map((c) => c.id))
	assert.deepEqual(choices(), [['Clean', 'Clean 2'], ['1', '3']])
	assert.ok(b.ctx.actions.lower_third_swap.options.every((o) => o.allowCustom), 'a name or a variable can be typed too')
	assert.deepEqual(pressAction(b, 'lower_third_swap', { title: 'Clean', release: '3' }), ['LT SWAP Clean WITH 3'])
	assert.deepEqual([1, 2, 3].map((n) => b.ctx.variables[`lt_${n}_release`]), ['1', '', '3'])
	const is = (title, release) => askFeedback(b, 'lower_third_release_is', { title, release })
	const can = (title) => askFeedback(b, 'lower_third_swap_ready', { title })
	assert.deepEqual([is('Clean', '1'), is('Clean', '3'), is('Neon', '1'), can('Clean'), can('Neon')], [true, false, false, true, false])
	// the two changed places: the same names, the other releases, and a title on air waits
	b.socket.receive('STATE ' + JSON.stringify(show([{ ...one, release: 3, swaps: [] }, drawn, { ...three, release: 1, swaps: [] }], 'Clean')) + '\n')
	assert.deepEqual([is('Clean', '1'), is('Clean', '3'), can('Clean')], [false, true, false])
	assert.equal(b.ctx.variables.lt_1_release, '3')
	// a release taken in while the deck is up is among the choices
	b.socket.receive('STATE ' + JSON.stringify(show([one, drawn, three, { n: 4, name: 'Clean 3', package: 'Opening', release: 12, swaps: ['1', '3'] }])) + '\n')
	assert.deepEqual(choices(), [['Clean', 'Clean 2', 'Clean 3'], ['1', '3', '12']])
	// an older desk says nothing of releases
	const old = await boot({ state: show([{ n: 1, name: 'Clean' }]) })
	assert.deepEqual(old.ctx.actions.lower_third_swap.options.map((o) => o.choices), [[], []])
	assert.equal(old.ctx.variables.lt_1_release, '')
})

test("round 99 — the God's Eye's show network on the deck: the line and the worst link as variables, the worst link light as a feedback, a NETWORK key and lens; an older desk reads empty", async () => {
	const b = await boot()
	const v = variableValues(sampleState())
	assert.equal(v.eye_network, '2 apps · 2 links · 1 amber: Stagewatch Hall A — legacy') // STATE's eye.network, the Eye's own line
	assert.equal(v.eye_links_worst, 'amber')
	assert.equal(askFeedback(b, 'eye_links', { light: 'amber' }), true)
	assert.equal(askFeedback(b, 'eye_links', { light: 'red' }), false)
	assert.equal(askFeedback(b, 'eye_links', { light: 'green' }), false)
	// A desk before the fields, and one with no link, read empty and light nothing.
	const older = { ...sampleState(), eye: { headline: 'all green', worstLight: 'green', problems: 0 } }
	assert.equal(variableValues(older).eye_network, '')
	assert.equal(variableValues(older).eye_links_worst, '')
	const quiet = await boot({ state: older })
	for (const light of ['red', 'amber', 'green', 'grey']) assert.equal(askFeedback(quiet, 'eye_links', { light }), false)
	assert.equal(variableValues(emptyState()).eye_network, '')
	// The Eye page: LENS NETWORK and the NETWORK key, which presses the lens and is lit by the worst link.
	assert.ok(b.ctx.presets.eye_lens_network, 'the NETWORK lens has its key')
	assert.deepEqual(pressAction(b, 'eye_lens', { lens: 'network' }), ['EYE LENS network'])
	const key = b.ctx.presets.eye_network
	assert.ok(key, 'the Eye page has its NETWORK key')
	assert.equal(key.style.text, '$(patterns:eye_network)')
	assert.deepEqual(key.feedbacks.map((f) => [f.feedbackId, f.options.light]), [['eye_links', 'red'], ['eye_links', 'amber'], ['eye_links', 'green']])
	assert.deepEqual(key.steps[0].down.map((a) => [a.actionId, a.options.lens]), [['eye_lens', 'network']])
	assert.ok('eye_network' in variableDefinitions() && 'eye_links_worst' in variableDefinitions(), 'both variables are defined')
})
