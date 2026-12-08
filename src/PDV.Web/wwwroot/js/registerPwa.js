if ("serviceWorker" in navigator) {
    navigator.serviceWorker.register("/service-worker.js", { scope: "/" })
        .catch(error => console.error("Falha ao registrar o service worker do PDV.", error));
}
