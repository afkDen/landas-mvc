// Small helpers for every page. Pages work without this file; it only makes them nicer.
(function () {
  'use strict';

  // Read a message aloud after a redirect: screen readers only announce text that changes after the page opened.
  var status = document.getElementById('status');
  if (status && status.children.length > 0) {
    var message = Array.from(status.children);
    status.replaceChildren();
    setTimeout(function () { status.replaceChildren.apply(status, message); }, 100);
  }

  // After the server found a mistake, start at the first field to fix.
  var wrong = document.querySelector('form [aria-invalid="true"]');
  if (wrong) wrong.focus();

  // On a phone the tabs of the console and admin pages scroll sideways. Bring the open one into view.
  var tab = document.querySelector('.area-tabs [aria-current]');
  if (tab) tab.scrollIntoView({ inline: 'center', block: 'nearest' });

  // Settings: show a choice at once. "Save" keeps it.
  var look = document.querySelector('form[data-look]');
  if (look) {
    look.addEventListener('change', function () {
      var form = new FormData(look);
      window.landasTheme.apply([
        form.get('Theme'),
        form.get('Text'),
        form.getAll('HighContrast').includes('true') ? 'high' : 'normal',
        form.getAll('Motion').includes('true') ? 'on' : 'off',
      ]);
    });
  }

  // The panel beside a map becomes a sheet on a phone. Its handle steps between a peek, half and the full screen.
  var steps = ['peek', 'half', 'full'];
  document.querySelectorAll('[data-sheet]').forEach(function (sheet) {
    var handle = sheet.querySelector('.ls-sheet-grab');
    var startY = null;

    function go(step) {
      sheet.dataset.sheet = step;
      sheet.parentElement.dataset.sheetStep = step;
      handle.setAttribute('aria-label', step === 'full' ? handle.dataset.less : handle.dataset.more);
    }
    function move(by) {
      var next = steps[steps.indexOf(sheet.dataset.sheet) + by];
      if (next) go(next);
    }

    handle.addEventListener('pointerdown', function (event) {
      startY = event.clientY;
      handle.setPointerCapture(event.pointerId);
    });
    handle.addEventListener('click', function (event) {
      var distance = startY === null || event.detail === 0 ? 0 : startY - event.clientY;
      startY = null;
      if (Math.abs(distance) > 24) move(distance > 0 ? 1 : -1);
      else if (sheet.dataset.sheet === 'full') go('half');
      else move(1);
    });
    sheet.addEventListener('keydown', function (event) {
      if (event.key === 'Escape' && !event.target.closest('dialog')) move(-1);
    });
  });
})();
