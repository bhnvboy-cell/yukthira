// Command palette (U8, Ctrl+K): searches T-codes and modules through
// /ui-command-palette. Keyboard accessible; no inline handler.
(function () {
  'use strict';

  var dialog = document.getElementById('ykCommandPalette');
  if (!dialog) { return; }

  var input = dialog.querySelector('[data-palette-input]');
  var list = dialog.querySelector('[data-palette-results]');
  var timer = null;

  function open() {
    if (!dialog.open) { dialog.showModal(); }
    input.value = '';
    input.focus();
    search('');
  }

  function close() {
    if (dialog.open) { dialog.close(); }
  }

  function renderItems(items) {
    list.innerHTML = '';
    if (!items || items.length === 0) {
      var empty = document.createElement('li');
      empty.className = 'text-muted';
      empty.textContent = 'No matches.';
      list.appendChild(empty);
      return;
    }
    items.forEach(function (item) {
      var li = document.createElement('li');
      li.tabIndex = 0;
      li.setAttribute('role', 'option');
      li.dataset.route = item.route;
      li.style.cssText = 'padding:8px;border-radius:4px;cursor:pointer';
      li.textContent = item.code + '  ·  ' + item.title + '  (' + item.type + ')';
      function go() { if (item.route) { window.location.href = item.route; } }
      li.addEventListener('click', go);
      li.addEventListener('keydown', function (e) { if (e.key === 'Enter') { go(); } });
      li.addEventListener('mouseenter', function () { li.style.background = 'rgba(37,99,235,.08)'; });
      li.addEventListener('mouseleave', function () { li.style.background = ''; });
      list.appendChild(li);
    });
  }

  async function search(q) {
    try {
      var res = await fetch('/ui-command-palette?q=' + encodeURIComponent(q || ''),
        { headers: { 'Accept': 'application/json' } });
      if (!res.ok) { renderItems([]); return; }
      renderItems(await res.json());
    } catch (e) {
      renderItems([]);
    }
  }

  document.addEventListener('keydown', function (e) {
    if ((e.ctrlKey || e.metaKey) && (e.key || '').toLowerCase() === 'k') {
      e.preventDefault();
      if (dialog.open) { close(); } else { open(); }
      return;
    }
    if (e.key === 'Escape' && dialog.open) { close(); }
  });

  input.addEventListener('input', function () {
    clearTimeout(timer);
    timer = setTimeout(function () { search(input.value); }, 200);
  });

  document.querySelectorAll('[data-command-palette-open]').forEach(function (btn) {
    btn.addEventListener('click', open);
  });
})();
