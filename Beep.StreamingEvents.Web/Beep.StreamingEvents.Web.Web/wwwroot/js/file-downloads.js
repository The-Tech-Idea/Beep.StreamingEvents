(function () {
    function downloadText(fileName, content, contentType) {
        const blob = new Blob([content], { type: contentType || "text/plain;charset=utf-8" });
        const link = document.createElement("a");
        const url = URL.createObjectURL(blob);

        link.href = url;
        link.download = fileName;
        document.body.appendChild(link);
        link.click();
        link.remove();

        window.setTimeout(() => URL.revokeObjectURL(url), 0);
    }

    window.fileDownloads = {
        downloadText,
    };
})();