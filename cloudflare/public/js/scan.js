"use strict";
(() => {
    const start = document.getElementById("start-camera");
    const stop = document.getElementById("stop-camera");
    const message = document.getElementById("scan-message");
    let scanner, navigating = false;
    async function stopScanning() {
        if (scanner?.isScanning) await scanner.stop();
        stop.disabled = true; start.disabled = false;
    }
    start.addEventListener("click", async () => {
        if (!window.isSecureContext) { message.textContent = "手機相機需要 HTTPS 連線。請使用提供的 HTTPS 網址，或改用手動輸入。"; return; }
        if (typeof Html5Qrcode === "undefined") { message.textContent = "掃碼元件尚未載入，請重新整理或使用手動輸入。"; return; }
        start.disabled = true;
        try {
            if (!scanner) { document.querySelector(".scanner-placeholder")?.remove(); scanner = new Html5Qrcode("qr-reader"); }
            await scanner.start({ facingMode: "environment" }, { fps: 10, qrbox: { width: 220, height: 220 } }, async value => {
                if (navigating) return;
                const code = value.trim();
                if (!/^DOC-\d{4}-\d{4,9}$/.test(code)) { message.textContent = "這不是本系統的公文標籤，請掃描 DOC 開頭的公文 QR。"; return; }
                navigating = true;
                message.textContent = "已讀取公文編號，正在查詢…";
                await stopScanning();
                window.location.assign("/Home/Index?q=" + encodeURIComponent(code));
            }, () => {});
            stop.disabled = false;
            message.textContent = "相機已開啟，請對準公文標籤。";
        } catch (error) {
            start.disabled = false; stop.disabled = true;
            message.textContent = "無法開啟相機。請確認瀏覽器相機權限、HTTPS 連線，或改用手動輸入。";
        }
    });
    stop.addEventListener("click", async () => { await stopScanning(); message.textContent = "已停止掃描。"; });
    window.addEventListener("pagehide", () => { if (scanner?.isScanning) scanner.stop().catch(() => {}); });
})();
