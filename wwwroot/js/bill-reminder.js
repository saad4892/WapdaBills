// Bill Reminder popup (Sample 1, Saad 2026-12-17): shows after delay OR
// scroll %, close suppresses for N days, signup never shows again.
(function () {
  var root = document.getElementById('billReminder');
  if (!root) return;
  var KEY = 'brp-state';
  var state = {};
  try { state = JSON.parse(localStorage.getItem(KEY) || '{}'); } catch (e) { }
  if (state.subscribed) return;
  if (state.suppressUntil && Date.now() < state.suppressUntil) return;

  var delay = (parseInt(root.dataset.delay, 10) || 28) * 1000;
  var scrollPct = parseInt(root.dataset.scroll, 10) || 50;
  var suppressDays = parseInt(root.dataset.suppress, 10) || 14;
  var shown = false, timer = null;

  function save() { try { localStorage.setItem(KEY, JSON.stringify(state)); } catch (e) { } }
  function show() {
    if (shown) return;
    shown = true;
    clearTimeout(timer);
    window.removeEventListener('scroll', onScroll);
    root.hidden = false;
    document.body.style.overflow = 'hidden';
    var email = document.getElementById('brpEmail');
    if (email && window.innerWidth > 640) email.focus();
  }
  function close(suppress) {
    root.hidden = true;
    document.body.style.overflow = '';
    if (suppress) {
      state.suppressUntil = Date.now() + suppressDays * 86400000;
      save();
    }
  }
  function onScroll() {
    var h = document.documentElement;
    var max = h.scrollHeight - h.clientHeight;
    if (max > 0 && (h.scrollTop / max) * 100 >= scrollPct) show();
  }
  timer = setTimeout(show, delay);
  window.addEventListener('scroll', onScroll, { passive: true });

  root.addEventListener('click', function (e) {
    if (e.target === root) close(true);
    if (e.target.closest('[data-brp-close]')) close(true);
    if (e.target.closest('[data-brp-done]')) close(false);
  });
  document.addEventListener('keydown', function (e) {
    if (e.key === 'Escape' && !root.hidden) close(true);
  });

  var btn = root.querySelector('[data-brp-submit]');
  var err = root.querySelector('[data-brp-error]');
  btn.addEventListener('click', function () {
    var email = document.getElementById('brpEmail').value.trim();
    var ref = document.getElementById('brpRef').value.trim();
    err.hidden = true;
    if (!/^[^@\s]+@[^@\s]+\.[^@\s]{2,}$/.test(email)) {
      err.textContent = 'Please enter a valid email address.';
      err.hidden = false;
      return;
    }
    btn.disabled = true;
    btn.querySelector('span').textContent = 'Setting reminder…';
    fetch('/api/bill-reminder', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ email: email, reference: ref, source: location.pathname })
    }).then(function (r) { return r.json().then(function (j) { return { ok: r.ok, j: j }; }); })
      .then(function (res) {
        if (!res.ok || !res.j.ok) throw new Error(res.j.error || 'Something went wrong. Please try again.');
        state.subscribed = true;
        save();
        root.querySelector('[data-brp-form]').hidden = true;
        var success = root.querySelector('[data-brp-success]');
        if (res.j.duplicate)
          root.querySelector('[data-brp-success-text]').textContent =
            'You are already on the list with this email. We will email you 2–3 days before your bill due date every month.';
        success.hidden = false;
      })
      .catch(function (e) {
        err.textContent = e.message;
        err.hidden = false;
        btn.disabled = false;
        btn.querySelector('span').textContent = 'Remind Me';
      });
  });
})();
