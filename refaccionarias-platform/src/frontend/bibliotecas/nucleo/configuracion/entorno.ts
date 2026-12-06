import { InjectionToken } from '@angular/core';

/**
 * Configuración del entorno que la aplicación entrega al núcleo. La aplicación la fija en
 * `entorno.ts`; solo la compilación de desarrollo la sustituye por `entorno.desarrollo.ts`
 * (angular.json, fileReplacements), y por eso el token de terminal de desarrollo nunca entra en
 * la compilación de producción (IT-012, criterio 9).
 */
export interface Banderas {
  /**
   * El servidor genera la contraseña inicial del usuario nuevo y la entrega una sola vez (IT-015).
   * Apagada: el administrador captura la contraseña inicial, como en IT-011.
   */
  readonly contrasenaInicialGeneradaPorServidor: boolean;
  /**
   * El desbloqueo de pantalla usa `POST /core/sesiones/verificar` y muestra los intentos que quedan
   * (IT-015). Apagada hasta que IT-015 esté integrada: el desbloqueo abre una sesión nueva.
   */
  readonly verificarParaDesbloquear: boolean;
  /**
   * La PC se identifica con un par de claves (IT-017, SYN-001a, ADR-016): se activa con un código,
   * firma un desafío al iniciar y renovar la sesión, y `X-Dispositivo` lleva su `dispositivoId`.
   * Apagada: todo sigue como antes, con el token de terminal de desarrollo. Se enciende cuando el
   * servidor de SYN-001a esté integrado.
   */
  readonly pcConParDeClaves: boolean;
  /**
   * La interfaz de SPEC-CORE-002 (IT-020): diálogo de autorización ante el 428, bandeja de
   * autorizaciones, bitácora, parámetros, catálogos, series, módulos e indicador de respaldo. Apagada
   * hasta que el servidor de CORE-002 esté integrado: con ella apagada, nada cambia.
   */
  readonly core002: boolean;
  /**
   * La interfaz de TER-001 y CAT-001 (IT-024): terceros, contactos, direcciones, condiciones, historial,
   * unidades, conceptos, clasificaciones, listas y precios, cambio masivo e importación. Apagada hasta que
   * el servidor de IT-023 esté integrado: con ella apagada, `/clientes` y `/catalogo` siguen siendo la
   * pantalla pendiente y nada cambia. El 428 del precio bajo el costo también necesita `core002`.
   */
  readonly terCat: boolean;
  /**
   * La interfaz de INV-001 e INV-002 (IT-030): almacenes y ubicaciones, existencias, kardex, movimiento manual,
   * existencia inicial, reservas, negativos, valuación, conteos, ajustes, traspasos, mínimos, resurtido y sin
   * movimiento. Apagada hasta que el servidor de IT-031 esté integrado: con ella apagada, `/existencias` sigue
   * siendo la pantalla pendiente y nada cambia. El 428 del negativo y de los límites también necesita `core002`.
   */
  readonly inv: boolean;
  /**
   * La interfaz de AUT (IT-032; SPEC-AUT-001 §5.1): búsqueda de mostrador por número, texto o vehículo, navegación por
   * vehículo, ficha de la parte, aplicaciones y su revisión, referencias cruzadas, vínculos, números alternos,
   * versiones del catálogo y el vehículo de la unidad. Apagada hasta que el servidor de AUT esté integrado: con ella
   * apagada, `/catalogo` y las unidades no cambian en nada. Las pantallas viven en `/catalogo`, así que también
   * necesitan `terCat`.
   */
  readonly aut: boolean;
  /**
   * La interfaz de SPEC-VEN-001 y SPEC-POS-001 (IT-033): venta de mostrador, cobro, ventas en espera, documentos, reglas de
   * descuento, cajas, turnos, movimientos, arqueo, corte a ciegas, reapertura, pendientes de cobro y comprobante. Apagada
   * hasta que el servidor de ventas y caja esté integrado: con ella apagada, `/venta`, `/ventas` y `/caja` siguen siendo la
   * pantalla pendiente y nada cambia. El 428 de las excepciones también necesita `core002`.
   */
  readonly venPos: boolean;
  /**
   * Cotizaciones (SPEC-VEN-002, IT-042): la pantalla, guardar una venta como cotización, convertir y corregir. Apagada hasta que
   * su servidor esté integrado: sin ella no hay ruta, menú, botón ni dirección que lleve a una cotización, aunque `venPos`
   * esté encendida (IT-049).
   */
  readonly cotizaciones: boolean;
  /**
   * Cancelación, devolución y saldo a favor de una venta (IT-049): los botones de «Cancelar la venta» y «Devolver» del documento
   * y aplicar saldo a favor a un pendiente. Apagada hasta que su servidor esté integrado, aunque `venPos` esté encendida.
   */
  readonly devoluciones: boolean;
  /**
   * La interfaz de SPEC-COM-001 (IT-038): compras, recepción completa o en partes con lector, dañados, recibir de más con
   * autorización, corregir hacia menos, cerrar, cancelar, devolver a proveedor e historial de costos. Apagada hasta que el
   * servidor de compras esté integrado: con ella apagada, `/compras` sigue siendo la pantalla pendiente y nada cambia. El 428
   * de recibir de más y de corregir también necesita `core002`.
   */
  readonly com: boolean;
  /**
   * La interfaz de SPEC-FIN-001 (IT-038): línea de crédito, documentos por cobrar, abonos (el cobro entra por caja), reversa
   * de un abono, saldos a favor y estado de cuenta. Apagada hasta que el servidor de crédito esté integrado: con ella apagada,
   * `/credito` sigue siendo la pantalla pendiente y nada cambia. Los abonos también necesitan `venPos`; el 428 de la reversa,
   * `core002`.
   */
  readonly fin: boolean;
  /**
   * Seguimiento de clientes (IT-061; SPEC-CRM-001 §6.1): «Seguimiento» en el menú (tareas, cotizaciones, equipo,
   * indicadores), «Mis pendientes» en el inicio, la pestaña de seguimiento en la ficha del tercero y el seguimiento
   * de cotizaciones. Encendida desde IT-078. Con ella apagada no hay menú, ni peticiones a `/crm`, ni pestañas, y nada
   * cambia.
   */
  readonly crm: boolean;
  /**
   * La interfaz de SPEC-REP-001 (IT-057): lista de reportes, pantalla común de consulta, exportación a hoja de cálculo y PDF, y
   * «Mis exportaciones». Encendida desde que pasó el recorrido contra el servidor real (IT-057): con ella apagada no hay ruta,
   * entrada de menú ni petición a `/rep`.
   */
  readonly rep: boolean;
  /**
   * Facturación (IT-073; SPEC-FIS-001 §6.1): «Configuración fiscal» en Administración. Apagada: sin PAC ni valores del
   * contador no se enciende; sin ruta, sin entrada de menú y sin peticiones a `/fis`.
   */
  readonly fis: boolean;
  /**
   * Anticipos de clientes (IT-101; SPEC-VEN-003 §5.1, «Anticipos»): «Anticipos» en Ventas, recibir en caja, consultar y
   * devolver. Apagada fuera de desarrollo: con ella apagada no hay ruta, entrada de menú ni petición. También necesita
   * `venPos`; el 428 de la devolución, `core002`.
   */
  readonly anticipos: boolean;
  /**
   * Taller (IT-389; SPEC-TAL-001 §6.1, punto 8): «Taller» en el menú, recepción de unidades, ficha de la orden y
   * configuración (listas de verificación y campos obligatorios). Apagada hasta que el servidor de TAL esté integrado:
   * con ella apagada no hay entrada de menú ni ruta `/taller/...` (sigue la pantalla pendiente) ni peticiones a `/tal`.
   */
  readonly taller: boolean;
}

export interface Entorno {
  /** Ruta base de la API, sin barra final (por ejemplo `/api/v1`). */
  readonly urlApi: string;
  /**
   * Token de la terminal para el encabezado `X-Dispositivo`. `null` en producción: el
   * enrolamiento de terminales llega con SYN. Con la bandera `pcConParDeClaves` encendida ya no se
   * usa: el encabezado lleva el `dispositivoId` de la PC. Nunca se escribe en el navegador.
   */
  readonly tokenTerminal: string | null;
  /** Banderas de contratos que dependen de otra iteración del servidor. Ausentes: todas apagadas. */
  readonly banderas?: Partial<Banderas>;
}

export const ENTORNO = new InjectionToken<Entorno>('ENTORNO');
