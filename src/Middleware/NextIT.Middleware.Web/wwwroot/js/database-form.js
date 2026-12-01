// Database form: show SQL login fields only for SQL authentication, and the "Test connection" button.
(function () {
  function sync(form) {
    var sql = !!form.querySelector('.auth-radio[value="SqlServer"]:checked');
    form.querySelectorAll('.sql-only').forEach(function (el) { el.style.display = sql ? '' : 'none'; });
    form.querySelectorAll('.win-only').forEach(function (el) { el.style.display = sql ? 'none' : ''; });
  }

  document.querySelectorAll('form.db-form-host').forEach(function (form) {
    form.querySelectorAll('.auth-radio').forEach(function (r) { r.addEventListener('change', function () { sync(form); }); });
    sync(form);

    var btn = form.querySelector('[data-test-url]');
    var out = form.querySelector('.test-result');
    if (!btn) return;
    btn.addEventListener('click', function () {
      btn.disabled = true;
      out.className = 'test-result alert alert-secondary mt-3';
      out.textContent = 'Testing connection…';
      fetch(btn.getAttribute('data-test-url'), { method: 'POST', body: new FormData(form) })
        .then(function (r) { return r.json(); })
        .then(function (j) {
          out.className = 'test-result alert mt-3 ' + (j.ok ? 'alert-success' : 'alert-danger');
          out.textContent = j.message;
        })
        .catch(function (e) {
          out.className = 'test-result alert alert-danger mt-3';
          out.textContent = 'Request failed: ' + e;
        })
        .finally(function () { btn.disabled = false; });
    });
  });
})();
