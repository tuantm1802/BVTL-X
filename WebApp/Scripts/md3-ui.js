/* ==========================================================================
   Google Material Design 3 — Lightweight UI Helper (DAS / BVTL-X)
   Provides: md3Toast (Snackbar), md3ApplyThemeColor (Dynamic Color),
             Top App Bar elevation on scroll, and subtle button ripple.
   ========================================================================== */
(function () {
    'use strict';

    var DEFAULT_SEED = '#1A73E8';
    var LEGACY_DEFAULT_HEX = '#4E73DF';
    var HEX_RE = /^#[0-9A-Fa-f]{6}$/;

    function ensureSnackbarHost() {
        var host = document.getElementById('md3-snackbar-host');
        if (!host) {
            host = document.createElement('div');
            host.id = 'md3-snackbar-host';
            host.setAttribute('aria-live', 'polite');
            document.body.appendChild(host);
        }
        return host;
    }

    /**
     * Show a Material 3 Snackbar toast notification.
     * @param {string} message Text to display (rendered safely via textContent).
     * @param {string} [type] 'success' | 'ok' | 'error' | 'warning' | 'info'
     */
    window.md3Toast = function (message, type) {
        if (!message) return;
        var norm = String(type || 'info').toLowerCase();
        var host = ensureSnackbarHost();

        var el = document.createElement('div');
        el.className = 'md3-snackbar';
        var iconName = 'info';
        if (norm === 'error' || norm === 'danger') {
            el.classList.add('is-error');
            iconName = 'error';
        } else if (norm === 'success' || norm === 'ok') {
            el.classList.add('is-success');
            iconName = 'check_circle';
        } else if (norm === 'warning' || norm === 'warn') {
            el.classList.add('is-warning');
            iconName = 'warning';
        }

        var icon = document.createElement('span');
        icon.className = 'material-symbols-rounded md-20';
        icon.textContent = iconName;

        var text = document.createElement('span');
        text.textContent = String(message);

        var closeBtn = document.createElement('button');
        closeBtn.type = 'button';
        closeBtn.className = 'md3-snackbar-close';
        closeBtn.setAttribute('aria-label', 'Đóng');
        var closeIcon = document.createElement('span');
        closeIcon.className = 'material-symbols-rounded md-18';
        closeIcon.textContent = 'close';
        closeBtn.appendChild(closeIcon);

        var remove = function () {
            el.classList.remove('show');
            setTimeout(function () { if (el.parentNode) el.parentNode.removeChild(el); }, 180);
        };
        closeBtn.addEventListener('click', remove);

        el.appendChild(icon);
        el.appendChild(text);
        el.appendChild(closeBtn);
        host.appendChild(el);

        // Trigger transition on next frame
        requestAnimationFrame(function () { el.classList.add('show'); });

        var timeout = (norm === 'error' || norm === 'danger') ? 6000 : 4000;
        setTimeout(remove, timeout);
    };

    /**
     * Apply a Material You dynamic seed color from BVTL_DU_AN.ThemeColor.
     * Falls back to Google Workspace Blue (#1A73E8) if empty, invalid, or legacy SB Admin 2 default.
     * @param {string} hex
     */
    window.md3ApplyThemeColor = function (hex) {
        var clean = (hex || '').trim();
        if (!HEX_RE.test(clean) || clean.toUpperCase() === LEGACY_DEFAULT_HEX) {
            clean = DEFAULT_SEED;
        }
        document.documentElement.style.setProperty('--md-seed', clean);
    };

    // Subtle elevation on Top App Bar when scrolling
    function bindTopbarScroll() {
        var topbar = document.querySelector('.topbar');
        if (!topbar) return;
        var update = function () {
            if (window.scrollY > 4) topbar.classList.add('is-scrolled');
            else topbar.classList.remove('is-scrolled');
        };
        window.addEventListener('scroll', update, { passive: true });
        update();
    }

    // Lightweight M3 ripple respecting prefers-reduced-motion
    function bindRipple() {
        if (window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches) return;
        document.addEventListener('pointerdown', function (ev) {
            var target = ev.target.closest('.btn, .md3-tab');
            if (!target || target.disabled) return;
            var rect = target.getBoundingClientRect();
            var size = Math.max(rect.width, rect.height);
            var ripple = document.createElement('span');
            ripple.className = 'md3-ripple';
            ripple.style.width = size + 'px';
            ripple.style.height = size + 'px';
            ripple.style.left = (ev.clientX - rect.left - size / 2) + 'px';
            ripple.style.top = (ev.clientY - rect.top - size / 2) + 'px';
            target.appendChild(ripple);
            setTimeout(function () { if (ripple.parentNode) ripple.parentNode.removeChild(ripple); }, 560);
        }, { passive: true });
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', function () {
            bindTopbarScroll();
            bindRipple();
        });
    } else {
        bindTopbarScroll();
        bindRipple();
    }
})();
