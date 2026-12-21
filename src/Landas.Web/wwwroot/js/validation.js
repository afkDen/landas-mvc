// Small additions to the standard browser checks: tell screen readers which field is wrong, and check while typing
// only a field that already had a mistake, so nobody is told off before they finish.
(function ($) {
  'use strict';
  $.validator.setDefaults({
    onkeyup: function (element) {
      if (element.name in this.invalid) this.element(element);
    },
    highlight: function (element, errorClass, validClass) {
      $(element).addClass(errorClass).removeClass(validClass).attr('aria-invalid', 'true');
    },
    unhighlight: function (element, errorClass, validClass) {
      $(element).removeClass(errorClass).addClass(validClass).removeAttr('aria-invalid');
    },
  });
})(jQuery);
