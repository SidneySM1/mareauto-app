// Testes rodam no fuso do Brasil em qualquer máquina (inclusive Windows, onde `TZ=... vitest` não funciona).
// O globalSetup roda no processo principal antes dos workers, que herdam o TZ.
export default function setup() {
    process.env.TZ = "America/Sao_Paulo";
}
