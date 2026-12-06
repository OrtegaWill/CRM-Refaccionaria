import type { Entorno } from '@nucleo';

/**
 * Entorno de producción. Sin token de terminal: el enrolamiento de terminales llega con SYN y
 * hasta entonces un servidor de producción rechaza el inicio de sesión desde aquí (403). La
 * configuración «development» de angular.json sustituye este archivo por entorno.desarrollo.ts
 * (IT-012, criterio 9; la herramienta `salida` comprueba que el token no llegó al paquete).
 */
export const entorno: Entorno = {
  urlApi: '/api/v1',
  tokenTerminal: null,
  // Las dos primeras están encendidas desde IT-019: el servidor de IT-015 ya cumple su contrato. En producción `pcConParDeClaves` y `core002` están encendidas (IT-024).
  banderas: {
    contrasenaInicialGeneradaPorServidor: true,
    verificarParaDesbloquear: true,
    pcConParDeClaves: true,
    // Encendidas en producción (IT-024, a pedido del aprobador): sin token de terminal de desarrollo, la PC entra con su par de claves; el servidor de CORE-002 ya está integrado (IT-021).
    core002: true,
    // Encendida: el servidor de TER-001 y CAT-001 (IT-023) ya está integrado (IT-024).
    terCat: true,
    // Encendida: el servidor de INV-001 e INV-002 (IT-031) ya está integrado.
    inv: true,
    // Encendida: catálogo automotriz, integrado y recorrido (IT-032, IT-054).
    aut: true,
    // Encendida: ventas y caja, integradas y recorridas (IT-033, IT-052).
    venPos: true,
    // Encendidas: cotizaciones (IT-052); cancelación, devolución y saldo a favor (IT-049, IT-054).
    cotizaciones: true,
    devoluciones: true,
    // Compras y crédito encendidas: integrados y recorridos (IT-038, IT-052).
    com: true,
    fin: true,
    // Encendida: seguimiento integrado (IT-060, IT-061) y recorrido contra el servidor real (IT-078).
    crm: true,
    // Reportes encendidos: integrados y recorridos contra el servidor real (IT-056, IT-057).
    rep: true,
    // Facturación apagada: sin PAC ni valores del contador (SPEC-FIS-001; IT-073).
    fis: false,
    // Encendidos: demostración de cierre aprobada y gerente y supervisor autorizan devolverlos (IT-101, IT-171; DEC-204).
    anticipos: true,
    // Taller apagado: su servidor (OC-06 a OC-08) aún no está en main; encenderlo es decisión aparte (IT-389).
    taller: false,
  },
};
