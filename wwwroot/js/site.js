// Please see documentation at https://learn.microsoft.com/aspnet/core/client-side/bundling-and-minification
// for details on configuring this project to bundle and minify static web assets.

// Install the web app like a normal phone application when the browser supports it.
(function () {
    let deferredInstallPrompt = null;
    const installButton = document.getElementById('pwaInstallButton');

    window.addEventListener('beforeinstallprompt', function (event) {
        event.preventDefault();
        deferredInstallPrompt = event;
        if (installButton) {
            installButton.hidden = false;
        }
    });

    if (installButton) {
        installButton.addEventListener('click', async function () {
            if (!deferredInstallPrompt) return;

            deferredInstallPrompt.prompt();
            await deferredInstallPrompt.userChoice;
            deferredInstallPrompt = null;
            installButton.hidden = true;
        });
    }

    window.addEventListener('appinstalled', function () {
        deferredInstallPrompt = null;
        if (installButton) {
            installButton.hidden = true;
        }
    });

    if ('serviceWorker' in navigator) {
        window.addEventListener('load', function () {
            navigator.serviceWorker.register('/service-worker.js').catch(function (error) {
                console.warn('PWA service worker could not be registered.', error);
            });
        });
    }
})();

// Firebase Web Push registration. The browser asks for permission only after
// the user clicks the bell; an already-approved device renews its token quietly.
(function () {
    const notificationButton = document.querySelector('.topbar-actions > .icon-button');
    const toast = document.getElementById('pushNotificationToast');
    const config = window.ArenahazelnutFirebaseConfig;
    if (!notificationButton || !config || !window.firebase || !('serviceWorker' in navigator) || !('Notification' in window)) return;

    let messaging = null;
    let messageHandlerAttached = false;
    let toastTimer = null;

    function showToast(message, isError) {
        if (!toast) return;
        toast.textContent = message;
        toast.classList.toggle('push-notification-toast-error', Boolean(isError));
        toast.hidden = false;
        window.clearTimeout(toastTimer);
        toastTimer = window.setTimeout(function () { toast.hidden = true; }, 5200);
    }

    function markEnabled() {
        notificationButton.classList.add('notifications-enabled');
        notificationButton.title = 'Известувањата се вклучени';
        notificationButton.setAttribute('aria-label', 'Известувањата се вклучени');
        const icon = notificationButton.querySelector('i');
        if (icon) {
            icon.classList.remove('bi-bell');
            icon.classList.add('bi-bell-fill');
        }
    }

    async function registerPush(showFeedback) {
        try {
            if (typeof firebase.messaging.isSupported === 'function' && !await firebase.messaging.isSupported()) {
                throw new Error('messaging/unsupported-browser');
            }

            const permission = Notification.permission === 'granted'
                ? 'granted'
                : await Notification.requestPermission();
            if (permission !== 'granted') {
                if (showFeedback) showToast('Известувањата не се дозволени во прелистувачот.', true);
                return;
            }

            if (!firebase.apps.length) firebase.initializeApp(config);
            messaging = firebase.messaging();
            const registration = await navigator.serviceWorker.ready;
            const options = { serviceWorkerRegistration: registration };
            const vapidKey = window.ArenahazelnutFirebaseVapidKey;
            if (vapidKey) options.vapidKey = vapidKey;
            const currentToken = await messaging.getToken(options);
            if (!currentToken) throw new Error('FCM token was not created');

            const csrfToken = document.getElementById('aiAssistantToken')?.value || '';
            const response = await fetch('/Account/SaveFcmToken', {
                method: 'POST',
                headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': csrfToken },
                body: JSON.stringify({ token: currentToken })
            });
            if (!response.ok) throw new Error('FCM token could not be saved');

            markEnabled();
            if (showFeedback) showToast('Известувањата на телефонот се вклучени.');

            if (!messageHandlerAttached) {
                messageHandlerAttached = true;
                messaging.onMessage(function (payload) {
                    const title = payload.notification?.title || payload.data?.title || 'Arenahazelnut';
                    const body = payload.notification?.body || payload.data?.body || '';
                    showToast(`${title}${body ? ` · ${body}` : ''}`);
                });
            }
        } catch (error) {
            console.warn('Arenahazelnut push registration failed.', error);
            if (showFeedback) {
                const errorCode = error?.code || '';
                let message = 'Не можев да ги вклучам известувањата. Обиди се повторно.';
                if (Notification.permission === 'denied' || errorCode === 'messaging/permission-blocked') {
                    message = 'Известувањата се блокирани. Вклучи ги од Site settings на browser-от.';
                } else if (errorCode === 'messaging/unsupported-browser') {
                    message = 'Овој browser не поддржува web push. Користи Chrome или инсталирај ја апликацијата на телефонот.';
                } else if (errorCode === 'messaging/failed-service-worker-registration') {
                    message = 'Не можев да го активирам сервисот за известувања. Освежи ја страната и обиди се повторно.';
                } else if (String(error?.message || '').toLowerCase().includes('vapid')) {
                    message = 'Firebase Web Push key не е прифатен. Провери ја Firebase конфигурацијата.';
                }
                showToast(message, true);
            }
        }
    }

    notificationButton.addEventListener('click', function () { registerPush(true); });
    if (Notification.permission === 'granted') {
        window.setTimeout(function () { registerPush(false); }, 700);
    }
})();

// Short packaging celebration after a sale or reservation is saved.
(function () {
    const celebration = document.querySelector('[data-packing-celebration]');
    if (!celebration) return;

    let closed = false;
    function closeCelebration() {
        if (closed) return;
        closed = true;
        celebration.classList.add('is-closing');
        window.setTimeout(function () { celebration.remove(); }, 500);
    }

    celebration.querySelector('[data-packing-close]')?.addEventListener('click', closeCelebration);
    window.setTimeout(closeCelebration, 4700);
})();

// Floating Arenahazelnut AI assistant: draggable launcher, chat and safe navigation actions.
(function () {
    const root = document.getElementById('aiAssistant');
    const launcher = document.getElementById('aiAssistantLauncher');
    const panel = document.getElementById('aiAssistantPanel');
    const closeButton = document.getElementById('aiAssistantClose');
    const form = document.getElementById('aiAssistantForm');
    const input = document.getElementById('aiAssistantInput');
    const messages = document.getElementById('aiAssistantMessages');
    const token = document.getElementById('aiAssistantToken');
    if (!root || !launcher || !panel || !form || !input || !messages) return;

    const positionKey = 'arenahazelnut.ai.launcher.position';
    let dragging = false;
    let moved = false;
    let suppressClick = false;
    let pointerId = null;
    let startX = 0;
    let startY = 0;
    let startLeft = 0;
    let startTop = 0;

    function clamp(value, min, max) {
        return Math.min(Math.max(value, min), max);
    }

    function setLauncherPosition(left, top, persist) {
        const maxLeft = Math.max(10, window.innerWidth - launcher.offsetWidth - 10);
        const maxTop = Math.max(10, window.innerHeight - launcher.offsetHeight - 10);
        launcher.style.left = `${clamp(left, 10, maxLeft)}px`;
        launcher.style.top = `${clamp(top, 10, maxTop)}px`;
        launcher.style.bottom = 'auto';
        if (persist) {
            localStorage.setItem(positionKey, JSON.stringify({ left: parseInt(launcher.style.left, 10), top: parseInt(launcher.style.top, 10) }));
        }
    }

    try {
        const saved = JSON.parse(localStorage.getItem(positionKey) || 'null');
        if (saved && Number.isFinite(saved.left) && Number.isFinite(saved.top)) {
            setLauncherPosition(saved.left, saved.top, false);
        }
    } catch (_) { /* Ignore malformed local position data. */ }

    function openAssistant() {
        panel.hidden = false;
        launcher.setAttribute('aria-expanded', 'true');
        window.setTimeout(() => input.focus(), 80);
    }

    function closeAssistant() {
        panel.hidden = true;
        launcher.setAttribute('aria-expanded', 'false');
    }

    launcher.addEventListener('pointerdown', function (event) {
        if (event.button !== 0) return;
        dragging = true;
        moved = false;
        pointerId = event.pointerId;
        startX = event.clientX;
        startY = event.clientY;
        const rect = launcher.getBoundingClientRect();
        startLeft = rect.left;
        startTop = rect.top;
        launcher.setPointerCapture(pointerId);
        launcher.classList.add('dragging');
        event.preventDefault();
    });

    launcher.addEventListener('pointermove', function (event) {
        if (!dragging || event.pointerId !== pointerId) return;
        const dx = event.clientX - startX;
        const dy = event.clientY - startY;
        if (Math.abs(dx) > 4 || Math.abs(dy) > 4) moved = true;
        if (moved) setLauncherPosition(startLeft + dx, startTop + dy, false);
    });

    launcher.addEventListener('pointerup', function (event) {
        if (!dragging || event.pointerId !== pointerId) return;
        dragging = false;
        launcher.classList.remove('dragging');
        if (moved) {
            suppressClick = true;
            setLauncherPosition(launcher.getBoundingClientRect().left, launcher.getBoundingClientRect().top, true);
        }
        launcher.releasePointerCapture(pointerId);
        pointerId = null;
    });

    launcher.addEventListener('click', function () {
        if (suppressClick) {
            suppressClick = false;
            return;
        }
        if (panel.hidden) openAssistant(); else closeAssistant();
    });

    closeButton?.addEventListener('click', closeAssistant);
    window.addEventListener('resize', function () {
        if (launcher.style.top && launcher.style.left) {
            setLauncherPosition(launcher.getBoundingClientRect().left, launcher.getBoundingClientRect().top, true);
        }
    });

    function addMessage(text, role) {
        const item = document.createElement('div');
        item.className = `ai-message ai-message-${role}`;
        if (role === 'assistant') {
            const avatar = document.createElement('span');
            avatar.className = 'ai-message-avatar';
            avatar.innerHTML = '<i class="bi bi-stars"></i>';
            item.appendChild(avatar);
        }
        const bubble = document.createElement('div');
        bubble.textContent = text;
        item.appendChild(bubble);
        messages.appendChild(item);
        messages.scrollTop = messages.scrollHeight;
        return item;
    }

    function addLoading() {
        const item = document.createElement('div');
        item.className = 'ai-message ai-message-assistant ai-message-loading';
        item.innerHTML = '<span class="ai-message-avatar"><i class="bi bi-stars"></i></span><div>Размислувам <span class="ai-dots"><span></span><span></span><span></span></span></div>';
        messages.appendChild(item);
        messages.scrollTop = messages.scrollHeight;
        return item;
    }

    function addActions(actions) {
        if (!Array.isArray(actions) || actions.length === 0) return;
        const row = document.createElement('div');
        row.className = 'ai-assistant-actions';
        actions.forEach(function (action) {
            if (!action || !action.url || !action.label) return;
            const link = document.createElement('a');
            link.className = 'ai-assistant-action';
            link.href = action.url;
            link.innerHTML = `<i class="bi ${action.icon || 'bi-arrow-up-right'}"></i>`;
            const label = document.createElement('span');
            label.textContent = action.label;
            link.appendChild(label);
            row.appendChild(link);
        });
        if (row.children.length) messages.appendChild(row);
        messages.scrollTop = messages.scrollHeight;
    }

    async function askAssistant(question) {
        const message = (question || input.value).trim();
        if (!message) return;
        input.value = '';
        input.style.height = 'auto';
        addMessage(message, 'user');
        const loading = addLoading();
        try {
            const response = await fetch('/Assistant/Ask', {
                method: 'POST',
                headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': token?.value || '' },
                body: JSON.stringify({ message })
            });
            const data = await response.json();
            loading.remove();
            if (!response.ok) throw new Error(data.error || 'Неуспешно барање');
            addMessage(data.reply || 'Немам одговор за ова прашање.', 'assistant');
            addActions(data.actions);
        } catch (error) {
            loading.remove();
            addMessage('Не можев да одговорам моментално. Провери ја конекцијата и обиди се повторно.', 'assistant');
            console.warn('Arenahazelnut AI request failed.', error);
        }
    }

    form.addEventListener('submit', function (event) {
        event.preventDefault();
        askAssistant();
    });

    input.addEventListener('input', function () {
        input.style.height = 'auto';
        input.style.height = `${Math.min(input.scrollHeight, 82)}px`;
    });

    input.addEventListener('keydown', function (event) {
        if (event.key === 'Enter' && !event.shiftKey) {
            event.preventDefault();
            form.requestSubmit();
        }
    });

    panel.querySelectorAll('[data-ai-question]').forEach(function (button) {
        button.addEventListener('click', function () {
            askAssistant(button.getAttribute('data-ai-question') || '');
        });
    });
})();

// Open the account menu without leaving the current page.
(function () {
    const toggle = document.getElementById('profileMenuToggle');
    const menu = document.getElementById('profileMenu');
    if (!toggle || !menu) return;

    function closeMenu() {
        menu.hidden = true;
        toggle.setAttribute('aria-expanded', 'false');
    }

    toggle.addEventListener('click', function (event) {
        event.stopPropagation();
        const shouldOpen = menu.hidden;
        menu.hidden = !shouldOpen;
        toggle.setAttribute('aria-expanded', String(shouldOpen));
    });

    document.addEventListener('click', function (event) {
        if (!menu.contains(event.target) && !toggle.contains(event.target)) {
            closeMenu();
        }
    });

    document.addEventListener('keydown', function (event) {
        if (event.key === 'Escape') closeMenu();
    });
})();

// Admin shortcuts are intentionally separate from the bottom mobile navigation.
(function () {
    const toggle = document.getElementById('adminMenuToggle');
    const menu = document.getElementById('adminQuickMenu');
    if (!toggle || !menu) return;

    function closeMenu() {
        menu.hidden = true;
        toggle.setAttribute('aria-expanded', 'false');
    }

    toggle.addEventListener('click', function (event) {
        event.stopPropagation();
        const shouldOpen = menu.hidden;
        menu.hidden = !shouldOpen;
        toggle.setAttribute('aria-expanded', String(shouldOpen));
    });

    document.addEventListener('click', function (event) {
        if (!menu.contains(event.target) && !toggle.contains(event.target)) closeMenu();
    });

    document.addEventListener('keydown', function (event) {
        if (event.key === 'Escape') closeMenu();
    });
})();
