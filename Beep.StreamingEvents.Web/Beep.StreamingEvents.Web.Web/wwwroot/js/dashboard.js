(function () {
    function sanitizeClone(root) {
        root.querySelectorAll("script").forEach((node) => node.remove());
    }

    function copyComputedStyles(source, target) {
        const computed = window.getComputedStyle(source);
        const styleText = Array.from(computed)
            .map((name) => `${name}:${computed.getPropertyValue(name)};`)
            .join("");

        target.setAttribute("style", styleText);

        if (source instanceof HTMLInputElement && target instanceof HTMLInputElement) {
            target.value = source.value;
        }

        if (source instanceof HTMLTextAreaElement && target instanceof HTMLTextAreaElement) {
            target.value = source.value;
            target.textContent = source.value;
        }

        if (source instanceof HTMLSelectElement && target instanceof HTMLSelectElement) {
            target.value = source.value;
        }

        const sourceChildren = Array.from(source.children);
        const targetChildren = Array.from(target.children);
        for (let index = 0; index < sourceChildren.length; index += 1) {
            copyComputedStyles(sourceChildren[index], targetChildren[index]);
        }
    }

    function buildSnapshot(elementId) {
        const source = document.getElementById(elementId);
        if (!source) {
            throw new Error("Dashboard element not found.");
        }

        const clone = source.cloneNode(true);
        sanitizeClone(clone);
        copyComputedStyles(source, clone);
        clone.setAttribute("xmlns", "http://www.w3.org/1999/xhtml");

        const rect = source.getBoundingClientRect();
        const width = Math.max(1, Math.ceil(rect.width));
        const height = Math.max(1, Math.ceil(rect.height));
        const bodyStyle = window.getComputedStyle(document.body);
        const background = bodyStyle.backgroundColor || "#ffffff";
        const markup = new XMLSerializer().serializeToString(clone);
        const svg = [
            '<?xml version="1.0" encoding="UTF-8"?>',
            `<svg xmlns="http://www.w3.org/2000/svg" width="${width}" height="${height}" viewBox="0 0 ${width} ${height}">`,
            `<rect width="100%" height="100%" fill="${background}" />`,
            `<foreignObject width="100%" height="100%">${markup}</foreignObject>`,
            "</svg>",
        ].join("");

        return { svg, width };
    }

    function downloadBlob(blob, fileName) {
        const link = document.createElement("a");
        const url = URL.createObjectURL(blob);

        link.href = url;
        link.download = fileName;
        document.body.appendChild(link);
        link.click();
        link.remove();

        window.setTimeout(() => URL.revokeObjectURL(url), 0);
    }

    function escapeHtml(value) {
        return value
            .replaceAll("&", "&amp;")
            .replaceAll("<", "&lt;")
            .replaceAll(">", "&gt;")
            .replaceAll('"', "&quot;")
            .replaceAll("'", "&#39;");
    }

    function exportAsImage(elementId, fileName) {
        const snapshot = buildSnapshot(elementId);
        const blob = new Blob([snapshot.svg], { type: "image/svg+xml;charset=utf-8" });
        downloadBlob(blob, `${fileName}.svg`);
    }

    function exportAsPdf(elementId, title) {
        const snapshot = buildSnapshot(elementId);
        const blob = new Blob([snapshot.svg], { type: "image/svg+xml;charset=utf-8" });
        const url = URL.createObjectURL(blob);
        const printWindow = window.open("", "_blank", "noopener,noreferrer");

        if (!printWindow) {
            URL.revokeObjectURL(url);
            throw new Error("Allow pop-ups to export the dashboard as PDF.");
        }

        const safeTitle = escapeHtml(title);
        printWindow.document.write(`<!DOCTYPE html>
<html lang="en">
<head>
    <meta charset="utf-8">
    <title>${safeTitle}</title>
    <style>
        body {
            margin: 0;
            padding: 24px;
            background: #ffffff;
            font-family: Arial, sans-serif;
        }

        img {
            display: block;
            width: min(100%, ${snapshot.width}px);
            margin: 0 auto;
        }

        @page {
            margin: 0.5in;
        }
    </style>
</head>
<body>
    <img src="${url}" alt="${safeTitle}">
</body>
</html>`);
        printWindow.document.close();
        printWindow.onload = () => {
            printWindow.focus();
            printWindow.print();
            window.setTimeout(() => {
                URL.revokeObjectURL(url);
                printWindow.close();
            }, 500);
        };
    }

    window.dashboardOverview = {
        exportAsImage,
        exportAsPdf,
    };
})();