// TESTE DE RENDER do convite de instalação.
//
// POR QUE ELE EXISTE: na Onda 2b a tela de Lembretes subiu EM BRANCO e nenhum teste pegou, porque
// os testes cobriam rótulo e cliente de API, não a renderização. `renderToStaticMarkup` monta a
// árvore sem navegador: qualquer `throw` em tempo de render (slot faltando, `undefined.algo`, hook
// fora de provider) vira teste vermelho aqui. Os efeitos NÃO rodam, então o `PwaInstall` inteiro é
// montado pelo caminho "ainda não houve beforeinstallprompt", que é exatamente o caso de 99% das
// visitas — e é esse que não pode quebrar nenhuma tela.
import { StrictMode } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { MemoryRouter } from "react-router";
import { describe, expect, it } from "vitest";
import {
    ConviteDeInstalacao,
    DESCRICAO_CONVITE,
    PwaInstall,
    ROTULO_DISPENSAR,
    ROTULO_INSTALAR,
    TITULO_CONVITE,
    podeConvidar,
} from "@/components/shared/pwa-install";

function render(elemento: React.ReactElement, rota = "/") {
    return renderToStaticMarkup(
        <StrictMode>
            <MemoryRouter initialEntries={[rota]}>{elemento}</MemoryRouter>
        </StrictMode>,
    );
}

describe("ConviteDeInstalacao", () => {
    it("mostra título, motivo, o botão de instalar e o de dispensar", () => {
        const html = render(<ConviteDeInstalacao aoInstalar={() => {}} aoDispensar={() => {}} />);

        expect(html).toContain(TITULO_CONVITE);
        expect(html).toContain(DESCRICAO_CONVITE);
        expect(html).toContain(ROTULO_INSTALAR);
        // O "x" é só ícone: sem rótulo acessível, um leitor de tela anuncia "botão" e nada mais.
        expect(html).toContain(`aria-label="${ROTULO_DISPENSAR}"`);
        expect(html).toContain(`aria-label="${TITULO_CONVITE}"`);
    });

    it("o ícone do app é decorativo e aponta para um arquivo que existe", () => {
        const html = render(<ConviteDeInstalacao aoInstalar={() => {}} aoDispensar={() => {}} />);

        expect(html).toContain('src="/icons/icone-192.png"');
        expect(html).toContain('alt=""');
    });

    it("fica acima da barra inferior no celular e no canto no desktop", () => {
        const html = render(<ConviteDeInstalacao aoInstalar={() => {}} aoDispensar={() => {}} />);

        // A barra inferior tem 64 px + área segura; sem o deslocamento o convite cobre as abas.
        expect(html).toContain("bottom-[calc(5rem+env(safe-area-inset-bottom,0px))]");
        expect(html).toContain("lg:bottom-6");
        // Alvo de toque mínimo (CONTEXTO §5.3).
        expect(html).toContain("min-h-11");
    });
});

describe("PwaInstall", () => {
    it("monta sem lançar e não mostra nada enquanto o navegador não oferecer a instalação", () => {
        expect(render(<PwaInstall />)).toBe("");
        expect(render(<PwaInstall />, "/os/1234")).toBe("");
    });
});

describe("podeConvidar", () => {
    it("convida nas telas do sistema", () => {
        expect(podeConvidar("/")).toBe(true);
        expect(podeConvidar("/os")).toBe(true);
        expect(podeConvidar("/os/1234")).toBe(true);
        expect(podeConvidar("/patio")).toBe(true);
        expect(podeConvidar("/agenda")).toBe(true);
    });

    // O link `/p/*` é do DONO DO CARRO. Convidar o cliente a instalar o sistema da oficina é
    // convite para a pessoa errada, e ainda por cima na tela em que ele vai aprovar um orçamento.
    it("não convida nas páginas públicas do cliente", () => {
        expect(podeConvidar("/p/os/token-longo")).toBe(false);
        expect(podeConvidar("/p/aprovacao/token-longo")).toBe(false);
        expect(podeConvidar("/p/pesquisa/token-longo")).toBe(false);
        expect(podeConvidar("/p/optout")).toBe(false);
    });

    it("não convida antes de entrar", () => {
        expect(podeConvidar("/login")).toBe(false);
        expect(podeConvidar("/convite/abc")).toBe(false);
        expect(podeConvidar("/recuperar-senha")).toBe(false);
        expect(podeConvidar("/redefinir-senha/abc")).toBe(false);
    });

    it("não convida por cima das telas cheias", () => {
        expect(podeConvidar("/radar")).toBe(false);
        expect(podeConvidar("/os/nova")).toBe(false);
        expect(podeConvidar("/os/1234/checkin")).toBe(false);
        expect(podeConvidar("/os/1234/entrega")).toBe(false);
    });

    // "/pesquisas" começa com "/p" e é tela DA OFICINA. Prefixo sem a barra barraria a tela errada.
    it("não confunde /pesquisas e /perfil com o /p/ do cliente", () => {
        expect(podeConvidar("/pesquisas")).toBe(true);
        expect(podeConvidar("/perfil")).toBe(true);
    });
});
