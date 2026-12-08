let dotNetReference;

function atualizarConexao() {
    if (dotNetReference) {
        dotNetReference.invokeMethodAsync("AtualizarConexao", navigator.onLine);
    }
}

export function observarConexao(reference) {
    dotNetReference = reference;
    window.addEventListener("online", atualizarConexao);
    window.addEventListener("offline", atualizarConexao);
    return navigator.onLine;
}

export function pararObservacao() {
    window.removeEventListener("online", atualizarConexao);
    window.removeEventListener("offline", atualizarConexao);
    dotNetReference = undefined;
}
