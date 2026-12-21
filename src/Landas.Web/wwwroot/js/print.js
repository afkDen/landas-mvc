// The "Print or save as PDF" button. Without this file the browser's own print command does the same.
document.querySelectorAll('[data-print]').forEach(function (button) {
  button.addEventListener('click', function () { window.print(); });
});
