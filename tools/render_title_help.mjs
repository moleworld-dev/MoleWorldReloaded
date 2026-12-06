// Rasterize the bundled handbook once at import time. Players use only WindEngine images.
import { spawn } from "node:child_process";
import { existsSync } from "node:fs";
import { mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { setTimeout as delay } from "node:timers/promises";

const output = process.argv[2];
if (!output) throw new Error("Pass the destination assets/ui directory");
const input = [];
for await (const chunk of process.stdin) input.push(chunk);
const html = Buffer.concat(input).toString("utf8");
const browser = [process.env.MoleWorldHelpBrowser,
    "C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe",
    "C:/Program Files/Google/Chrome/Application/chrome.exe",
    "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome",
    "/usr/bin/chromium", "/usr/bin/google-chrome"].find(name => name && existsSync(name));
if (!browser) throw new Error("Set MoleWorldHelpBrowser to a local Chromium executable");
const profile = await mkdtemp(path.join(os.tmpdir(), "mole-help-"));
const child = spawn(browser, ["--headless", "--disable-gpu", "--hide-scrollbars", "--disable-background-networking",
    "--no-first-run", "--remote-debugging-address=127.0.0.1", "--remote-debugging-port=0",
    "--user-data-dir=" + profile, "about:blank"], { windowsHide: true, stdio: "ignore" });
const exited = new Promise(resolve => child.once("exit", resolve));
let socket;
try {
    let port;
    for (let i = 0; i < 150 && !port; i++) {
        if (child.exitCode !== null) throw new Error("The headless renderer exited during startup");
        try { port = (await readFile(path.join(profile, "DevToolsActivePort"), "utf8")).split(/\r?\n/)[0]; }
        catch { await delay(100); }
    }
    if (!port) throw new Error("The headless renderer did not expose its local control port");
    const pages = await (await fetch("http://127.0.0.1:" + port + "/json/list")).json();
    socket = new WebSocket(pages.find(tab => tab.type === "page").webSocketDebuggerUrl);
    await new Promise((resolve, reject) => { socket.onopen = resolve; socket.onerror = reject; });
    let counter = 0;
    const pending = new Map();
    socket.onmessage = ({ data }) => {
        const message = JSON.parse(data), callback = pending.get(message.id);
        if (callback) {
            pending.delete(message.id);
            if (message.error) callback.reject(new Error(message.error.message)); else callback.resolve(message.result);
        }
    };
    const call = (method, params = {}) => new Promise((resolve, reject) => {
        const id = ++counter;
        pending.set(id, { resolve, reject });
        socket.send(JSON.stringify({ id, method, params }));
    });
    await call("Page.enable");
    await call("Network.enable");
    await call("Network.setBlockedURLs", { urls: ["http://*", "https://*", "file://*"] });
    await call("Emulation.setDeviceMetricsOverride", { width: 1024, height: 648, deviceScaleFactor: 1, mobile: false });
    await call("Emulation.setDefaultBackgroundColorOverride", { color: { r: 0, g: 0, b: 0, a: 0 } });
    const tree = await call("Page.getFrameTree");
    await call("Page.setDocumentContent", { frameId: tree.frameTree.frame.id, html });
    const measured = await call("Runtime.evaluate", { awaitPromise: true, returnByValue: true, expression: `(async () => {
        await document.fonts.ready;
        const links = Array.from(document.querySelectorAll('a[href^="#"]')).map(link => {
            const target = document.getElementsByName(link.hash.slice(1))[0];
            if (!target) throw new Error("Missing original heading " + link.hash);
            const rect = link.getBoundingClientRect();
            return { title: link.innerText.trim(), x: Math.floor(rect.left), y: Math.floor(rect.top),
                w: Math.ceil(rect.right) - Math.floor(rect.left), h: Math.ceil(rect.bottom) - Math.floor(rect.top),
                target: Math.round(target.getBoundingClientRect().top) };
        });
        return { width: document.documentElement.clientWidth, height: document.documentElement.scrollHeight,
            paragraphs: document.querySelectorAll('body p').length, links };
    })()` });
    if (measured.exceptionDetails) throw new Error(measured.exceptionDetails.exception?.description);
    const layout = measured.result.value;
    if (layout.width !== 1024 || !layout.links.length || layout.height < 648) throw new Error("Unexpected handbook geometry");
    layout.tileHeight = 768;
    layout.tiles = [];
    for (let y = 0; y < layout.height; y += layout.tileHeight) {
        const height = Math.min(layout.tileHeight, layout.height - y);
        const name = "TitleHelpPage" + layout.tiles.length;
        const { data } = await call("Page.captureScreenshot", { format: "png", captureBeyondViewport: true,
            clip: { x: 0, y, width: layout.width, height, scale: 1 } });
        await writeFile(path.join(output, name + ".png"), Buffer.from(data, "base64"));
        layout.tiles.push(name);
    }
    await writeFile(path.join(output, "TitleHelpText.json"), JSON.stringify(layout, null, 2) + "\n");
    console.log("Original help:", layout.paragraphs, "paragraphs,", layout.links.length, "links,", layout.height, "px");
    await call("Browser.close").catch(() => {});
} finally {
    socket?.close();
    if (child.exitCode === null) child.kill();
    await exited;
    await rm(profile, { recursive: true, force: true, maxRetries: 5, retryDelay: 150 });
}
