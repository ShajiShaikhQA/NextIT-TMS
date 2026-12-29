// Bell icon: polls /notifications/summary every 20 seconds and fills the dropdown and the menu badge.
(function () {
  const list = document.getElementById('ntf-list');
  const count = document.getElementById('ntf-count');
  const pending = document.getElementById('nav-pending-devices');
  const enrollments = document.getElementById('nav-pending-enrollments');
  if (!list || !count) return;

  // Texts in the page language, written by _Layout.cshtml (Resources/i18n/*.json).
  const tx = window.nextitText || {};
  const fmt = (s, n) => String(s).replace('{0}', n);

  const icon = { critical: 'icon-alert-octagon text-danger', warning: 'icon-alert-triangle text-warning', info: 'icon-info text-info' };

  function ago(iso) {
    const s = (Date.now() - Date.parse(iso)) / 1000;
    if (s < 45) return tx.justNow || 'just now';
    if (s < 3600) return fmt(tx.minAgo || '{0} min ago', Math.floor(s / 60));
    if (s < 86400) return fmt(tx.hAgo || '{0} h ago', Math.floor(s / 3600));
    return fmt(tx.dAgo || '{0} d ago', Math.floor(s / 86400));
  }

  function el(tag, cls, text) {
    const e = document.createElement(tag);
    if (cls) e.className = cls;
    if (text) e.textContent = text;
    return e;
  }

  function render(data) {
    count.textContent = data.unread > 99 ? '99+' : String(data.unread);
    count.classList.toggle('d-none', data.unread === 0);
    if (pending) {
      pending.textContent = String(data.pendingDevices);
      pending.classList.toggle('d-none', data.pendingDevices === 0);
    }
    if (enrollments) {
      enrollments.textContent = String(data.pendingEnrollments || 0);
      enrollments.classList.toggle('d-none', !data.pendingEnrollments);
    }
    const alarms = document.getElementById('nav-access-alarms');
    if (alarms) {
      alarms.textContent = String(data.accessAlarms || 0);
      alarms.classList.toggle('d-none', !data.accessAlarms);
    }
    list.replaceChildren();
    if (data.items.length === 0) {
      list.appendChild(el('div', 'p-3 text-muted small', tx.noNotifications || 'No notifications yet.'));
      return;
    }
    for (const n of data.items) {
      const a = el('a', 'ntf-item' + (n.read ? '' : ' ntf-unread') + (n.resolved ? ' ntf-resolved' : ''));
      a.href = '/notifications/' + n.id + '/open';
      a.appendChild(el('i', 'feather ' + (icon[n.severity] || icon.info)));
      const body = el('div', 'flex-grow-1');
      body.appendChild(el('div', 'ntf-title', n.title + (n.resolved ? ' (' + (tx.resolved || 'resolved') + ')' : '')));
      if (n.message) body.appendChild(el('div', 'ntf-msg', n.message));
      body.appendChild(el('div', 'ntf-time', ago(n.created)));
      a.appendChild(body);
      list.appendChild(a);
    }
  }

  async function refresh() {
    try {
      const r = await fetch('/notifications/summary', { credentials: 'same-origin', headers: { Accept: 'application/json' } });
      if (r.ok && (r.headers.get('content-type') || '').includes('application/json')) render(await r.json());
    } catch {
      // Offline or signed out: try again on the next tick.
    }
  }

  refresh();
  setInterval(refresh, 20000);
})();
