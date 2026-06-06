document.documentElement.classList.add("js");

const postDesktopMessage = (message) => {
    if (window.chrome && window.chrome.webview) {
        window.chrome.webview.postMessage(message);
    }
};

document.querySelectorAll("[data-window-control]").forEach((button) => {
    const send = () => postDesktopMessage({
        type: "window-control",
        action: button.getAttribute("data-window-control")
    });

    button.addEventListener("click", send);
    button.addEventListener("keydown", (event) => {
        if (event.key === "Enter" || event.key === " ") {
            event.preventDefault();
            send();
        }
    });
});

const dragRegion = document.querySelector("[data-window-drag-region]");
if (dragRegion) {
    dragRegion.addEventListener("pointerdown", (event) => {
        if (event.button !== 0 || event.target.closest("[data-window-control]")) {
            return;
        }

        postDesktopMessage({ type: "window-control", action: "drag" });
    });
}
