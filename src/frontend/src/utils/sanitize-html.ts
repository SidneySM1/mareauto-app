// O texto dos termos é HTML escrito por um gestor e mostrado a todos os afiliados: passa sempre por aqui
// antes de ir para a tela (editor e leitura), para não deixar script nem atributo de evento passar.
import DOMPurify from "dompurify";

DOMPurify.addHook("afterSanitizeAttributes", (node) => {
    if (node.tagName === "A") {
        node.setAttribute("target", "_blank");
        node.setAttribute("rel", "noopener noreferrer");
    }
});

export const sanitizeHtml = (html: string) => imageUrlsToImages(DOMPurify.sanitize(html, { USE_PROFILES: { html: true }, ADD_ATTR: ["target"] }));

// Link de imagem colado como texto (ex.: "https://.../logo.svg") vira a própria imagem. Só em texto solto, fora de <a>.
const IMAGE_URL = /https?:\/\/[^\s"'<>]+?\.(?:svg|png|jpe?g|gif|webp)(?:\?[^\s"'<>]*)?(?=$|[^a-z0-9/._-]|[A-Z])/gi;
export const isImageUrl = (text: string) => /^https?:\/\/\S+\.(?:svg|png|jpe?g|gif|webp)(?:\?\S*)?$/i.test(text.trim());

function imageUrlsToImages(html: string) {
    if (!/https?:\/\//i.test(html)) return html;
    const root = document.createElement("div");
    root.innerHTML = html;
    const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
    const nodes: Text[] = [];
    while (walker.nextNode()) nodes.push(walker.currentNode as Text);
    for (const node of nodes) {
        if (node.parentElement?.closest("a")) continue;
        const text = node.data;
        IMAGE_URL.lastIndex = 0;
        if (!IMAGE_URL.test(text)) continue;
        IMAGE_URL.lastIndex = 0;
        const fragment = document.createDocumentFragment();
        let last = 0;
        for (const match of text.matchAll(IMAGE_URL)) {
            fragment.append(text.slice(last, match.index));
            const img = document.createElement("img");
            img.src = match[0];
            img.alt = "";
            fragment.append(img);
            last = match.index + match[0].length;
        }
        fragment.append(text.slice(last));
        node.replaceWith(fragment);
    }
    return root.innerHTML;
}
