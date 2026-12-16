// Accessibility enhancement (progressive enhancement):
// gives every form control an accessible name when the markup forgot one.
// Order: existing label/aria -> explicit label[for] -> nearest preceding
// label text in the same form group -> placeholder -> humanized field name.
(function () {
  'use strict';

  function humanize(name) {
    if (!name) return null;
    var last = name.replace(/[\[\]]/g, '.').split('.').filter(Boolean).pop();
    if (!last) return null;
    var words = last.replace(/[_-]+/g, ' ').replace(/([a-z])([A-Z])/g, '$1 $2').trim();
    return words.charAt(0).toUpperCase() + words.slice(1);
  }

  function precedingLabel(el) {
    var scope = el.closest('.mb-2, .mb-3, .col-md-3, .col-md-4, .col-md-6, .col-md-9, .col-12, .form-group, td, .card-body') || el.parentElement;
    if (scope) {
      var label = scope.querySelector('label');
      if (label && label.textContent.trim()) return label.textContent.trim();
    }
    var prev = el.previousElementSibling;
    while (prev) {
      if (prev.tagName === 'LABEL' && prev.textContent.trim()) return prev.textContent.trim();
      prev = prev.previousElementSibling;
    }
    return null;
  }

  function nameFor(el) {
    if (el.getAttribute('aria-label') || el.getAttribute('aria-labelledby')) return null;
    if (el.labels && el.labels.length) return null;
    if (el.id) {
      var explicit = document.querySelector('label[for="' + el.id.replace(/"/g, '\\"') + '"]');
      if (explicit) return null;
    }
    if (el.tagName === 'INPUT' && (el.type === 'submit' || el.type === 'button')) return null;
    if (el.type === 'checkbox' || el.type === 'radio') {
      var wrap = el.closest('label');
      if (wrap) return null;
    }
    var derived = precedingLabel(el) ||
      (el.getAttribute('placeholder') || '').trim() ||
      (el.title || '').trim() ||
      humanize(el.getAttribute('name') || el.id);
    return derived || null;
  }

  function apply() {
    document.querySelectorAll('input, select, textarea').forEach(function (el) {
      if (el.type === 'hidden') return;
      var name = nameFor(el);
      if (name) el.setAttribute('aria-label', name);
    });
  }

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', apply);
  } else {
    apply();
  }
})();
