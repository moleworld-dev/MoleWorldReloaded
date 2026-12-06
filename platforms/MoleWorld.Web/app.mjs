import { startBrowserGame } from './wind/wind-start.mjs';

const status = document.querySelector('#status');
const canvas = document.querySelector('#game');
async function prepareOffline() {
    const notice = document.querySelector('#offline');
    function announce(text, hide = false) {
        notice.textContent = text;
        notice.hidden = false;
        if (hide) setTimeout(() => { notice.hidden = true; }, 5000);
    }
    if (!('serviceWorker' in navigator)) return;
    try {
        const registration = await navigator.serviceWorker.register('./offline-worker.js', { updateViaCache: 'none' });
        if (registration.active) return;
        announce('正在保存离线游戏文件…');
        const installing = registration.installing;
        installing?.addEventListener('statechange', () => {
            if (installing.state === 'redundant') announce('离线文件保存失败，下次打开将重试。', true);
        });
        await navigator.serviceWorker.ready;
        announce('离线文件已就绪，可以断网游玩。', true);
    } catch {
        announce('离线文件保存失败，下次打开将重试。', true);
    }
}
void prepareOffline();
try {
    await startBrowserGame({ canvas });
    status.hidden = true;
} catch (error) {
    status.textContent = '庄园加载失败：' + (error?.message ?? error);
    console.error(error);
}
