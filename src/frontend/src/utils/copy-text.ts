// Copia texto para a área de transferência. navigator.clipboard só existe em contexto seguro (https ou
// localhost); aberto pelo IP da rede (http://192.168...) ele é undefined, então cai no execCommand antigo.
export async function copyText(text: string) {
    if (navigator.clipboard && window.isSecureContext) return navigator.clipboard.writeText(text);

    const el = document.createElement("textarea");
    el.value = text;
    el.setAttribute("readonly", "");
    el.style.position = "fixed";
    el.style.opacity = "0";
    // Dentro de modal, o focus trap do react-aria tira o foco de fora; por isso o textarea vai no próprio diálogo
    const host = document.activeElement?.closest("[role=dialog]") ?? document.body;
    const prev = document.activeElement as HTMLElement | null;
    host.appendChild(el);
    el.select();
    const ok = document.execCommand("copy");
    el.remove();
    prev?.focus();
    if (!ok) throw new Error("copy failed");
}
