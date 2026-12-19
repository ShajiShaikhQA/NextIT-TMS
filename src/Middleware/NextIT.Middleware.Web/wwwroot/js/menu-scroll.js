// Keeps the side menu where it was when a menu link opens another page (each page is a full page load).
(function () {
  var KEY = 'nextit.bridge.menu-scroll';

  function scroller() {
    return document.querySelector('.pc-sidebar .navbar-content .simplebar-content-wrapper') || document.querySelector('.pc-sidebar .navbar-content');
  }

  function save() {
    var el = scroller();
    if (el) {
      try { sessionStorage.setItem(KEY, String(el.scrollTop)); } catch (e) { /* storage off: nothing to keep */ }
    }
  }

  function restore() {
    var el = scroller();
    if (!el) return;
    var saved = null;
    try { saved = sessionStorage.getItem(KEY); } catch (e) { /* ignore */ }
    if (saved !== null) {
      el.scrollTop = Number(saved) || 0;
    } else {
      // First page of the visit: make sure the current item is visible.
      var active = el.querySelector('.pc-item.active');
      if (active && active.offsetTop > el.clientHeight) el.scrollTop = active.offsetTop - el.clientHeight / 2;
    }
  }

  window.addEventListener('load', function () {
    // SimpleBar wraps the menu on load; restore after it has built its scroll area.
    setTimeout(restore, 0);
    var el = scroller();
    if (el) el.addEventListener('scroll', save, { passive: true });
    document.querySelectorAll('.pc-sidebar a.pc-link').forEach(function (a) { a.addEventListener('click', save); });
  });
  window.addEventListener('beforeunload', save);
})();
