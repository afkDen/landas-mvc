// The page brings its words along in data-texts, already in the reader's language. This fills in names and times.

export function readTexts(element) {
  const texts = JSON.parse(element.dataset.texts);
  return (key, inputs = {}) => texts[key].replace(/\{(\w+)\}/g, (whole, name) => inputs[name] ?? whole);
}

// "7:52 pm", always in Philippine time.
export function clock(ms) {
  const time = new Intl.DateTimeFormat('en-US', { hour: 'numeric', minute: '2-digit', hour12: true, timeZone: 'Asia/Manila' });
  return time.format(ms).replace(/\u202f/g, ' ').toLowerCase();
}

// "40 m", "350 m" or "1.2 km": rounded to what a person can picture.
export function distance(meters) {
  if (meters < 95) return `${Math.max(10, Math.round(meters / 10) * 10)} m`;
  if (meters < 975) return `${Math.max(100, Math.round(meters / 50) * 50)} m`;
  return `${(meters / 1000).toFixed(1)} km`;
}

export function show(element, visible) {
  if (element) element.hidden = !visible;
}
