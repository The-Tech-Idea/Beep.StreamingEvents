// Clipboard helper — called from MessageValueViewer via IJSRuntime
window.copyToClipboard = async function (text) {
    try {
        await navigator.clipboard.writeText(text);
    } catch {
        // Fallback for browsers without clipboard API
        const el = document.createElement('textarea');
        el.value = text;
        el.style.position = 'fixed';
        el.style.opacity = '0';
        document.body.appendChild(el);
        el.focus();
        el.select();
        document.execCommand('copy');
        document.body.removeChild(el);
    }
};
