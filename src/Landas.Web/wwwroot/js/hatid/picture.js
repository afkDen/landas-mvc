// Shows a walk in a [data-picture] box: a plain drawing at once, and the street map over it when the map screens can
// load. walk: { line, at, names: { start, to, walker }, label }.
import { drawWalk } from './sketch.js';

export function showWalk(box, walk) {
  box.hidden = false;
  const sketch = box.querySelector('[data-sketch]');
  sketch.setAttribute('role', 'img');
  sketch.setAttribute('aria-label', walk.label);
  drawWalk(sketch, walk.line, walk.at, walk.names);
  const map = box.querySelector('[data-landas-screen]');
  map.walk = walk;
  map.dispatchEvent(new Event('hatid:walk'));
}
