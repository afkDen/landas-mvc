// A plain drawing of a shared walk: the way, where it began, where it ends and where the walker is now.
// Each mark has its own shape and its own name, so colour is never the only difference.

const WIDTH = 360;
const HEIGHT = 260;
const EDGE = 48;
const SVG = 'http://www.w3.org/2000/svg';

// Fits all points into the drawing, with north up.
function fit(points) {
  const squeeze = Math.cos((points[0][1] * Math.PI) / 180);
  const xs = points.map(([lon]) => lon * squeeze);
  const ys = points.map(([, lat]) => lat);
  const [left, right, low, high] = [Math.min(...xs), Math.max(...xs), Math.min(...ys), Math.max(...ys)];
  const scale = Math.min((WIDTH - 2 * EDGE) / Math.max(right - left, 1e-9), (HEIGHT - 2 * EDGE) / Math.max(high - low, 1e-9));
  return ([lon, lat]) => [
    WIDTH / 2 + (lon * squeeze - (left + right) / 2) * scale,
    HEIGHT / 2 - (lat - (low + high) / 2) * scale,
  ];
}

function path(way, className) {
  const line = document.createElementNS(SVG, 'path');
  line.setAttribute('d', way.map(([x, y], i) => `${i ? 'L' : 'M'}${x.toFixed(1)} ${y.toFixed(1)}`).join(' '));
  line.setAttribute('class', className);
  return line;
}

function mark(kind, [x, y], name) {
  const pin = document.createElement('span');
  pin.className = 'hatid-pin';
  pin.dataset.kind = kind;
  pin.style.left = `${(x / WIDTH) * 100}%`;
  pin.style.top = `${(y / HEIGHT) * 100}%`;
  const shape = document.createElement('span');
  shape.className = 'hatid-mark';
  shape.dataset.kind = kind;
  const label = document.createElement('span');
  label.className = 'hatid-pin-label';
  label.textContent = name;
  pin.append(shape, label);
  return pin;
}

// names: { start, to, walker }. at: the walker's position, or null before the first one.
export function drawWalk(host, line, at, names) {
  if (line.length < 2) return;
  const place = fit(at ? [...line, [at.lon, at.lat]] : line);
  const way = line.map(place);
  const svg = document.createElementNS(SVG, 'svg');
  svg.setAttribute('viewBox', `0 0 ${WIDTH} ${HEIGHT}`);
  svg.append(path(way, 'hatid-way-edge'), path(way, 'hatid-way'));

  const drawing = document.createElement('div');
  drawing.setAttribute('aria-hidden', 'true');
  drawing.append(svg, mark('start', way[0], names.start), mark('goal', way.at(-1), names.to));
  if (at) drawing.append(mark('you', place([at.lon, at.lat]), names.walker));
  host.replaceChildren(drawing);
}
