# Notas de la versión: paquete de la demostración del 4-ene-2027 — BORRADOR

Borrador contra `main` en `71384615c` (desde el paquete de `005af435a`). No es una liberación ni una aceptación. Cubre las 104 fusiones de primer padre del rango `005af435a..71384615c`. La versión final, al commit del congelamiento del sábado 2-ene, la hace IT-1439. Los números de sección son los de [`guia-de-prueba.md`](guia-de-prueba.md).

## Qué cambió que se ve en pantalla

Los textos que solo pasaron a «usted» van en **una** línea por área.

| Área | Cambio | PR y ficha |
|---|---|---|
| Inicio y pantalla general | El tablero ya no dice «Revisando…» detrás del cuadro de cambio de contraseña | PR 1257, IT-1357 |
| Inicio y pantalla general | Con el cambio de contraseña o la pantalla bloqueada, el fondo no pide lo rechazado ni dice «Cargando» | PR 1245, IT-1336 |
| Inicio y pantalla general | Textos del tablero de inicio en «usted» | PR 1278, IT-1370h |
| Caja | Textos de caja (turnos, comprobantes) en «usted»; va en la línea de Venta y mostrador | (ver Venta y mostrador) |
| Venta y mostrador | Textos de ventas, caja, devoluciones y anticipos en «usted» | PR 1272, IT-1370f |
| Venta y mostrador | El detalle de una venta ajena exige consultar, cobrar, devolver o cancelar | PR 1285, IT-1362 |
| Venta y mostrador | Llaves foráneas de Ventas, migración `ven/0018` (efecto por confirmar) | PR 1196, IT-1301 |
| Cotizaciones y anticipos | Textos de anticipos en «usted»; va en la línea de Venta y mostrador | (ver Venta y mostrador) |
| Devoluciones | Textos de devoluciones en «usted»; va en la línea de Venta y mostrador | (ver Venta y mostrador) |
| Existencias y traspasos | Textos de inventarios en «usted» (ajustes, almacenes, etc.) | PR 1220, IT-1287 |
| Existencias y traspasos | Textos de traspasos entre sucursales en «usted» | PR 1218, IT-1346 |
| Existencias y traspasos | Restos en «usted» y «el cero también se escribe» (conteo y versiones) | PR 1286, IT-1370k |
| Compras | Textos de compras en «usted» | PR 1271, IT-1370e |
| Catálogo y búsqueda por vehículo | Textos del catálogo (alta urgente, cambio masivo, importación) en «usted» | PR 1273, IT-1370c |
| Catálogo y búsqueda por vehículo | Textos de la búsqueda por vehículo y versiones en «usted» | PR 1277, IT-1370b |
| Clientes | Textos de terceros, crédito, inventarios y fiscal en «usted» | PR 1282, IT-1370d |
| Crédito y por pagar | Sin línea propia: sus textos van en la de Clientes | — |
| Seguimiento | Sin cambio propio en este rango | — |
| Reportes | «Ventas por periodo» por Día ya no muestra filas de días sin movimiento | PR 1251, IT-1338 |
| Administración y configuración | Los datos iniciales de core quedan sin «(valor de prueba)» y con acentos (migración `core/0030`) | PR 1255, IT-1339 |
| Administración y configuración | Un solo orden de bloqueo en las autorizaciones, sin error 1213 al pedir, consumir y aprobar | PR 1031, IT-1238 |
| Taller | El tablero avisa «Falta configurar para operar el taller» | PR 1267, IT-1361 |
| Taller | Dos textos de Taller en «usted» | PR 1214, IT-1334 |
| Instalación y equipos | Textos de dispositivo, portal y mensajes de inventarios en «usted» | PR 1270, IT-1370a |
| Instalación y equipos | Textos de muestra, equipo y mensajes de dispositivo en «usted» | PR 1258, IT-1352 |
| Instalación y equipos | La alerta de conciliación se apaga sola cuando la sucursal vuelve a cuadrar | PR 1244, IT-1319 |
| Instalación y equipos | Firma previa del salto de folios de una restauración | PR 1265, IT-1324 |
| Instalación y equipos | Tope y corte en la repetición de la conciliación diaria | PR 1254, IT-1347 |
| Instalación y equipos | Restauración R6: aplicar la recuperación (`aplicar-recuperacion`) | PR 777, IT-912 |
| Instalación y equipos | Comando `conciliar-base` | PR 684, IT-836 |
| Instalación y equipos | La sucursal acepta exactamente la autoridad que emite el central | PR 1213, IT-1335 |
| Instalación y equipos | El central normaliza `--dominio` a minúsculas | PR 1219, IT-1345 |
| Instalación y equipos | Huella y pruebas del instalador en Windows (efecto por confirmar) | PR 1266, IT-1048 |
| Instalación y equipos | Los guiones `cat/0008` y `rep/0004` son seguros sobre bases con datos | PR 1249, IT-1305 |

Cambios internos sin efecto en pantalla: 75 (documentación, fichas, decisiones, CI, pruebas, guiones de capturas e imágenes del manual, herramientas del instalador).

## Qué volver a probar

| Área | Sección de la guía de prueba |
|---|---|
| Inicio y pantalla general | 1. Antes de empezar |
| Caja | Paso 1. Abrir turno; Paso 10. Arqueo y corte |
| Venta y mostrador | Paso 2. Venta de contado; Paso 3. Venta a crédito |
| Cotizaciones y anticipos | Paso 5. Cotizar y convertir en venta |
| Devoluciones | Paso 7. Cancelar y devolver |
| Existencias y traspasos | Paso 9. Contar inventario (los traspasos entre sucursales no tienen sección) |
| Compras | Paso 6. Comprar y recibir |
| Catálogo y búsqueda por vehículo | 2.8 Catálogo automotriz; Paso 8. Buscar por vehículo |
| Clientes | Paso 12. Historial del cliente y comprobación de datos |
| Crédito y por pagar | Paso 3. Venta a crédito; Paso 4. Abonar |
| Seguimiento | Sin sección en la guía |
| Reportes | Paso 11. Revisar reportes |
| Administración y configuración | 2. Preparar la tienda de prueba (2.1 a 2.4) |
| Taller | 9. Taller |
| Instalación y equipos | 10. Portal central (solo desde el código fuente) |

## Lo que no entra en este paquete

- Lo fiscal nuevo de DEC-353 a DEC-360 es solo documentación.
- El PAC sigue en demo (DEC-295).
- FIS queda fuera de restauración y fusión (DEC-310).
