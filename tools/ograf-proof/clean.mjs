// The Clean lower third as an OGraf graphic, for the proof alone. A picture is a pure function of the instant it is asked
// for: nothing is added up from one goToTime to the next, and the frames may be asked for in any order.
// data = { width, height, letters: 'outlines' | 'live', design } with the design of clean.data.json.

const MARGIN = 60; // the design's distance from the edge, in pixels of a picture 1080 high
const UNSEEN = 0.002;

const eases = {
  Linear: (u) => u,
  EaseIn: (u) => u * u,
  EaseOut: (u) => 1 - (1 - u) * (1 - u),
  EaseInOut: (u) => u * u * (3 - 2 * u),
};

/** Where an element is at u, between the key before it and the key after it; the key after says how it is come to. */
export function poseAt(keys, u) {
  let before = null;
  let after = null;
  for (const k of keys) {
    if (k.U <= u) {
      if (!before || k.U >= before.U) before = k;
    } else if (!after || k.U < after.U) after = k;
  }
  if (!before || !after) return before ?? after;
  const e = eases[after.Ease]((u - before.U) / (after.U - before.U));
  return { X: before.X + (after.X - before.X) * e, Opacity: before.Opacity + (after.Opacity - before.Opacity) * e };
}

/** The phase and how far into it, in ms from the play action; null while nothing is on screen. */
export function phaseAt(design, timestamp, play, stop) {
  if (timestamp < play || timestamp >= stop + design.OutMs) return null;
  if (timestamp >= stop) return { keys: 'Out', u: (timestamp - stop) / design.OutMs };
  const into = timestamp - play;
  return into < design.InMs ? { keys: 'In', u: into / design.InMs } : { keys: 'In', u: 1 };
}

const ok = (more = {}) => ({ statusCode: 200, ...more });

export default class Clean extends HTMLElement {
  async load({ data }) {
    this.data = data;
    this.schedule = [];
    const canvas = document.createElement('canvas');
    canvas.width = data.width;
    canvas.height = data.height;
    canvas.style.cssText = 'position:absolute;left:0;top:0';
    this.append(canvas);
    this.g = canvas.getContext('2d');
    if (data.letters === 'live') await Promise.all(this.texts().map((e) => document.fonts.load(this.fontOf(e))));
    return ok();
  }

  async dispose() {
    this.replaceChildren();
    this.g = null;
    return ok();
  }

  async playAction() {
    return ok({ currentStep: 0 });
  }

  async stopAction() {
    return ok();
  }

  async updateAction({ data }) {
    this.data = { ...this.data, ...data };
    return ok();
  }

  async customAction() {
    return { statusCode: 400, statusMessage: 'there is none' };
  }

  async setActionsSchedule({ schedule }) {
    this.schedule = schedule;
    return ok();
  }

  /** Resolves when the picture of that instant is what the page shows. */
  async goToTime({ timestamp }) {
    const at = (type) => this.schedule.find((a) => a.action.type === type)?.timestamp ?? Infinity;
    this.draw(timestamp, at('playAction'), at('stopAction'));
    await new Promise((shown) => requestAnimationFrame(() => requestAnimationFrame(shown)));
    return ok();
  }

  texts() {
    return this.data.design.Elements.filter((e) => e.Kind === 'Text');
  }

  fontOf(e) {
    return `${e.Bold ? 600 : 400} ${e.FontSizePx}px "${this.data.fontFamily}"`;
  }

  draw(timestamp, play, stop) {
    const { design, width, height, letters } = this.data;
    const g = this.g;
    g.setTransform(1, 0, 0, 1, 0, 0);
    g.clearRect(0, 0, width, height);
    const phase = phaseAt(design, timestamp, play, stop);
    if (!phase) return;
    const scale = height / 1080;
    for (const e of design.Elements) {
      let { u } = phase;
      if (phase.keys === 'In' && u < 1 && e.DelayMs > 0) {
        const wait = Math.min(e.DelayMs, design.InMs - 1) / design.InMs;
        u = Math.min(1, Math.max(0, (u - wait) / (1 - wait)));
      }
      const pose = poseAt(e[phase.keys], u);
      if (pose.Opacity <= UNSEEN) continue;
      g.setTransform(scale, 0, 0, scale, MARGIN * scale + pose.X * scale, height - (MARGIN + design.Height) * scale);
      g.globalAlpha = Math.round(pose.Opacity * 255) / 255;
      g.fillStyle = e.Color;
      if (e.Kind === 'Bar') {
        g.beginPath();
        if (e.CornerPx > 0) g.roundRect(e.X, e.Y, e.W, e.H, e.CornerPx);
        else g.rect(e.X, e.Y, e.W, e.H);
        g.fill();
      } else if (letters === 'live') {
        g.font = this.fontOf(e);
        g.fontKerning = 'none';
        g.textBaseline = 'alphabetic';
        g.fillText(e.Text, e.LineX, e.Baseline);
      } else {
        g.translate(e.LineX, e.Baseline);
        g.fill(new Path2D(e.Outline));
      }
    }
  }
}
