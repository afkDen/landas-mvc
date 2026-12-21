// Small additions to the standard browser checks: tell screen readers which field is wrong, and check while typing
// only a field that already had a mistake, so nobody is told off before they finish.
(function ($) {
  'use strict';
  $.validator.setDefaults({
    onkeyup: false,
    highlight: function (element, errorClass, validClass) {
      $(element).addClass(errorClass).removeClass(validClass).attr('aria-invalid', 'true');
    },
    unhighlight: function (element, errorClass, validClass) {
      $(element).removeClass(errorClass).addClass(validClass).removeAttr('aria-invalid');
    },
  });
  // Also a mistake the server found. Its message goes away while typing, not when the field loses focus: the page
  // would move under the pointer and the press on the button would miss.
  $(document).on('input', 'form [aria-invalid="true"]', function () { $(this).valid(); });
})(jQuery);
