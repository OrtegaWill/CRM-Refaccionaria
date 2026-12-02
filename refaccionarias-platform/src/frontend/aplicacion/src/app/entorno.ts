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
    // Apagada hasta que el servidor de INV-001 e INV-002 (IT-031) esté integrado (IT-030).
    inv: false,
    // Apagada hasta que el servidor de AUT-001 esté integrado (IT-032).
    aut: false,
    // Apagada hasta que el servidor de ventas y caja esté integrado (IT-033).
    venPos: false,
    // Apagadas hasta que el servidor de compras y el de crédito estén integrados (IT-038).
    com: false,
    fin: false,
  },
};
