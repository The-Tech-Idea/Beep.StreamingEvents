window.messageBrowser = {
    scrollToAnchor(anchorId) {
        const element = document.getElementById(anchorId);
        if (!element) {
            return;
        }

        element.scrollIntoView({
            behavior: "smooth",
            block: "end"
        });
    }
};