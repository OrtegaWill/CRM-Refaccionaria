# Integraciones

Fase 3 — 2026-11-29 — Estado: PROPUESTO

La especificación de integraciones de las fuentes (X-07) no está en el repositorio. Este documento parte de lo que las fuentes mencionan y fija un patrón común.

## 1. Patrón

Cada sistema externo se usa a través de un **adaptador** dentro del módulo que lo necesita. El módulo define la interfaz que requiere ("timbrar este comprobante"); el adaptador traduce al proveedor concreto. Cambiar de proveedor es cambiar el adaptador.

Reglas:

1. Ninguna operación de negocio local espera a un sistema externo para confirmarse. La venta se confirma; la factura se encola.
2. Toda llamada externa tiene tiempo máximo, reintentos con espera creciente y registro de cada intento.
3. Las llamadas que pueden repetirse llevan una referencia propia para que el proveedor o el sistema detecten duplicados.
4. Las credenciales son secretos por empresa (sección 3 de `arquitectura-seguridad.md`).
5. Hay un adaptador simulado para pruebas; los ambientes de prueba no usan credenciales de producción.

## 2. Inventario de integraciones

| Integración | Módulo | Dirección | Entrega | Estado | Notas |
|---|---|---|---|---|---|
| PAC: timbrado y cancelación de CFDI 4.0 | FIS | Saliente | E1 | CONFIRMADO; proveedor PENDIENTE (DP-15) | Sin PAC elegido no se puede cerrar el contrato del adaptador |
| Correo electrónico: envío de facturas, cotizaciones y presupuestos | CORE (avisos) | Saliente | E1 facturas; V1 resto | CONFIRMADO [D-02 §3.8] | Servidor de correo configurable por empresa |
| Respaldo externo | Operación | Saliente | E1 | CONFIRMADO | Destino configurable |
| Impresora de comprobantes, lector, cajón | POS | Local | E1 | CONFIRMADO | Impresión por el navegador; el lector actúa como teclado; cajón por la impresora. Agente local si las pruebas lo exigen |
| Terminal bancaria | POS | Ninguna en E1 | E1 | CONFIRMADO (DEC-053) | Se captura la referencia. Integración directa: evaluación futura |
| Importación de hojas de cálculo: productos, precios, terceros, existencias iniciales, catálogo automotriz | CAT, TER, INV, AUT | Entrante | E1 | CONFIRMADO | Plantillas propias; las de las fuentes (X-08) no están |
| Servicios centrales | SYN | Saliente | V1 | CONFIRMADO | `arquitectura-sincronizacion.md` |
| Liga pública para autorizar presupuestos y para autofacturación | TAL, FIS (a través del central) | Entrante al central | V1 | CONFIRMADO [CAP-134, CAP-116] | El cliente final nunca se conecta a la sucursal |
| Mensajería (WhatsApp) | Módulo de mensajería futuro | Ambas | FUT | CONFIRMADO, posterior | Requiere proveedor oficial y consentimiento |
| Catálogo automotriz licenciado; decodificación de número de serie y placa | AUT | Entrante | FUT | CONFIRMADO, posterior (DEC-049) | Licencia por definir |
| Mercados en línea, tienda en línea | Módulo de canales futuro | Ambas | FUT | PENDIENTE (DP-31) | Regla de una sola fuente de existencia (BR-INV-011) |
| Contabilidad | Módulo futuro o sistema externo | Saliente | FUT | CONFIRMADO, posterior | Los eventos de venta, compra, pago y costo ya contienen lo necesario para pólizas |

## 3. PAC

Interfaz que el módulo fiscal necesita, sin importar el proveedor:

| Operación | Entrada | Salida |
|---|---|---|
| Timbrar | Comprobante armado y sellado, referencia propia | Folio fiscal, sello, XML timbrado; o rechazo con código y mensaje |
| Consultar estado | Folio fiscal | Vigente, cancelado, en proceso |
| Cancelar | Folio fiscal, motivo, folio que sustituye | Acuse o estado en proceso |

Comportamiento ante fallas:

| Falla | Tratamiento |
|---|---|
| Sin conexión o tiempo agotado | El comprobante queda en cola; se reintenta. Antes de reintentar un envío sin respuesta, se consulta si ya quedó timbrado, para no duplicar (BR-FIS-002) |
| Rechazo por datos | No se reintenta; se muestra el motivo al usuario para corregir |
| PAC caído por tiempo prolongado | La cola crece; alerta al administrativo. Un PAC de respaldo es una decisión comercial pendiente |

Qué debe decidirse con el PAC elegido: si arma y sella la sucursal o el proveedor, formato de la referencia propia, ambiente de pruebas y costo por timbre.

## 4. Eventos como interfaz de integración

Los eventos de la bandeja de salida son también la interfaz estable para integraciones futuras: un sistema contable, un almacén de datos o un canal en línea pueden consumirlos sin leer las tablas. Por eso los eventos tienen versión y contrato documentado (`catalogo-api.md` §7).

## 5. Lo que no se integra

- No hay acceso directo de terceros a la base de datos.
- No hay integración con sistemas previos del cliente: la carga inicial es por importación.
