import type { Entorno } from '@nucleo';

/**
 * Entorno de desarrollo (`ng serve`, `ng test`). El token de terminal es el FICTICIO del ejemplo
 * del servidor (src/backend/desarrollo/.env.ejemplo, `Plataforma__Dispositivo__Desarrollo__Token`);
 * si usted puso otro en su `.env`, cámbielo aquí SIN subirlo. Este archivo solo se compila con la
 * configuración «development»: la de producción usa entorno.ts, y la herramienta `salida` falla
 * si este valor aparece en el paquete.
 */
export const entorno: Entorno = {
  urlApi: '/api/v1',
  tokenTerminal: 'token-ficticio-de-terminal-de-desarrollo-0001',
  // Las dos primeras están encendidas desde IT-019: el servidor de IT-015 ya cumple su contrato. `pcConParDeClaves` sigue apagada hasta que SYN-001a esté integrado; para probarla en desarrollo, enciéndela aquí (ver LEEME).
  banderas: {
    contrasenaInicialGeneradaPorServidor: true,
    verificarParaDesbloquear: true,
    pcConParDeClaves: false,
    // Desarrollo: core002 encendida (el servidor de CORE-002 ya está integrado, IT-021); pcConParDeClaves sigue apagada porque el desarrollo usa el token de terminal.
    core002: true,
    // Encendida: el servidor de TER-001 y CAT-001 (IT-023) ya está integrado (IT-024).
    terCat: true,
    // Encendida: el servidor de INV-001 e INV-002 (IT-031) ya está integrado.
    inv: true,
    // Apagada hasta que el servidor de AUT-001 esté integrado (IT-032).
    aut: false,
    // Encendida: ventas y caja, integradas y recorridas (IT-033, IT-052).
    venPos: true,
    // Cotizaciones encendida (IT-052); cancelación, devolución y saldo a favor siguen apagadas (IT-049).
    cotizaciones: true,
    devoluciones: false,
    // Compras y crédito encendidas: integrados y recorridos (IT-038, IT-052).
    com: true,
    fin: true,
    // Apagada hasta que el servidor de reportes esté integrado (IT-056, IT-057).
    rep: false,
  },
};
