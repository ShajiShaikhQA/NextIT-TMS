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
      out.textContent = (window.nextitText || {}).testingConnection || 'Testing connection…';
      fetch(btn.getAttribute('data-test-url'), { method: 'POST', body: new FormData(form) })
        .then(function (r) {
          var type = r.headers.get('content-type') || '';
          if (!r.ok || type.indexOf('application/json') < 0) {
            throw new Error('the server answered ' + r.status + ' ' + r.statusText + (r.redirected ? ' (redirected – sign in again?)' : ''));
          }
          return r.json();
        })
        .then(function (j) {
          out.className = 'test-result alert mt-3 ' + (j.ok ? 'alert-success' : 'alert-danger');
          out.textContent = j.message;
        })
        .catch(function (e) {
          out.className = 'test-result alert alert-danger mt-3';
          out.textContent = ((window.nextitText || {}).requestFailed || 'Request failed:') + ' ' + (e && e.message ? e.message : e);
        })
        .finally(function () { btn.disabled = false; });
    });
  });
})();
