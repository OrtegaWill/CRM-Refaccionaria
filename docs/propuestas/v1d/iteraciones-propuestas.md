# Iteraciones propuestas — Ola V1-d: traspasos entre sucursales, existencia en red y reportes V1 (BORRADOR)

Plan técnico propuesto por un agente de planeación (DEC-032). No lanza nada: lo aprueba el coordinador y
asigna los IT-nnn. Rutas relativas a `refaccionarias-platform/`. Nombres provisionales V1D-xx.

## Entrada

- SPEC-INV-003 y SPEC-REP-002, **Aprobadas** (DEC-239, SC-032); enmiendas E-1 a E-4 aplicadas (SC-033):
  §8.8 y §13.3 de SPEC-SYN-002 ya llevan el regreso destino → origen y los eventos extendidos.
- DEC-237: **traspasos con existencia en red sí entran al 19 de diciembre**; el resto de REP-002 (consolidado,
  tablero, taller, CRM) puede quedar para la segunda entrega. Orden de la spec: «traspasos primero».
- Contraste con `main` (`ccc2ad1c`), ver `dudas.md`:
  - INV ya tiene el traspaso entre almacenes (`inv/0002`; `Traspasos.cs`; serie `inv.traspaso`; permisos
    `inv.traspaso.solicitar|autorizar|recibir`; eventos `inv.traspaso.solicitado|autorizado|rechazado|enviado|recibido|cerrado`).
    `inv_traspaso_linea` ya tiene `cantidad_enviada`, `cantidad_recibida`, `cantidad_danada`, `costo_envio`.
    `inv_traspaso.almacen_destino_id` es `NOT NULL` con CHECK `origen <> destino`. `inv_saldo.en_transito` existe.
  - No existen `inv_solicitud_red*`, `inv_traspaso_entrante`, `inv_recepcion_red*`, `inv_existencia_red`,
    `IExistenciaEnRed`, la serie `inv.solicitud_red` ni los eventos `inv.solicitud_red.*` e `inv.existencia.publicada`.
  - **No existe `IAplicadorDeCambioCentral`** (SPEC-INV-003 §5.3). IT-406 (SYN-01, abierta) congela en
    `Core.Contratos/Sincronizacion.cs` `IAplicadorDeEvento` (lado central). El flujo de cambios hacia la
    sucursal (§8.8) es SYN-06 (V1-a) y aún no existe (D-T01).
  - REP: `TablaDeModulos` le permite leer `ven, inv, pos, fin, cat`; **no** `com`, `tal`, `crm` ni `ter`.
    `rep.taller.consultar` y `rep.consolidado.consultar` están en `permisos.md` pero no se declaran en
    `DeclaracionReportes.cs`; `rep.compras.consultar`, `rep.pagar.consultar`, `rep.crm.consultar` no están
    en ninguno. No hay `IConsultasCompras`, `IConsultasPorPagar`, `IConsultasTaller` ni de CRM.
  - Migraciones libres hoy: `inv/0006`, `rep/0003`.

## Carriles y orden

```
I  INV servidor (serie):  IN1 ─► IN2 ─► IN3 ─► IN4 ─► IN5 ─► IQ1 ─► IN6 (= V1A-INV + adaptadores; tras SYN-06)
V  consumidores:          VE1 (VEN faltante) · AU1 (ficha de AUT)      tras IN1, cada uno en su carril
P  pantallas INV:         PI1 (tras IN3) ─► PI2 (tras IN5)
Q  consultas por módulo:  CQ1 (COM, tras V1-b C4) · FQ1 (FIN, tras V1-b F4) · TQ1 (TAL, tras E2) · MQ1 (CRM, tras V1-c CR3)
R  REP servidor (serie):  RP1 (tras CQ1, FQ1) ─► RP2 (tras IQ1) ─► RP3 (tras TQ1) ─► RP4 (tras MQ1) ─► RP5 (tras SYN-04, IN6) ─► RP6
PR pantallas REP:         PR1 (tras RP2) ─► PR2 (tras RP6)
Cierre:                   X1
```

- **Para el 19 de diciembre:** IN1 a IN5, PI1, PI2, VE1, AU1 y la demo con el arnés de dos sucursales
  (D-T01). IN6, REP y el consolidado pueden pasar a la segunda entrega sin romper lo anterior.
- Un solo programador en `Modulos/Inventarios` a la vez (spec §11; regla de exclusividad). V1A-INV (V1-a)
  es del mismo carril: se funde con IN6 para no abrir dos veces el módulo.
- Las consultas para reportes (`ConsultasParaReportes.cs`) las escribe el carril **del módulo dueño**
  (CQ1, FQ1, IQ1, TQ1, MQ1); REP solo arma reportes con ellas.

## Iteraciones

Todas **complejas** (DEC-104: inventario, costo, concurrencia, sincronización, dinero en por pagar).
Integración .NET obligatoria, ≤ 10 min por corrida local, revisor; aprobador al cierre. «2R» = segunda
revisión con Opus (DEC-170: inventario y dinero).

| Id | Qué | Spec / historias / AC | Archivos reservados (crea o modifica) | Depende | Modelo | Mutaciones que deben morir |
|---|---|---|---|---|---|---|
| **IN1** | Contrato y eventos congelados (L5): `inv/0006` con **todas** las tablas de §4 y el cambio de `inv_traspaso`; `IExistenciaEnRed`; cargas literales de los eventos de §5.2; serie `inv.solicitud_red`; existencia en red completa: publicar `inv.existencia.publicada` (D-T04), aplicarla en `inv_existencia_red`, `GET /inv/existencia-red` | INV-003 §4, §5.2, §5.3; US-INV-021; AC-INV-14 | ver ficha | IT-406 integrada; D-T01, D-T04, D-T05, B-01 | Sonnet | ver ficha |
| **IN2** | Solicitud entre sucursales: crear (destino), cancelar, ver enviadas y recibidas, rechazar (origen) y aplicar `inv.solicitud_red.*` en la otra sucursal | §5.1 (solicitudes), §6.1-6.2; RP-INV-02 | `Modulos/Inventarios/**`; `Pruebas/*/Inventarios/SolicitudesRed*` | IN1; D-T03 | Sonnet | aceptar sucursal de otra empresa; rechazar desde el destino; copia editable |
| **IN3** | Traspaso con `sucursalDestinoId`: crear (directo o desde solicitud), autorizar sin reservar, enviar con `costoEnvio` = promedio del origen y evento extendido; aplicar `inv.traspaso.enviado` en el destino (`inv_traspaso_entrante`, tránsito) | §5.1, §6.2-6.4; RP-INV-01, 02, 04, 06 | `Modulos/Inventarios/**`; `Pruebas/*/Inventarios/TraspasosRed*` | IN2; D-T06 | **Opus**, 2R | ver ficha |
| **IN4** | Recibir en el destino (total, parcial en varias entregas, con daño), entrada al costo de envío, resta de tránsito, `inv.traspaso.recibido`; 409 `inv.traspaso.aun_no_llega`; el origen refleja `recibidoParcial`/`recibido` | §5.1, §6.5-6.6, §8; RP-INV-03, 05 | `Modulos/Inventarios/**`; `Pruebas/*/Inventarios/RecepcionRed*` | IN3 | Sonnet, 2R | costo vigente del destino en vez del envío; recibido > enviado; entrada doble con evento repetido |
| **IN5** | Cierre con diferencia (motivo obligatorio, ajuste `solicitado`), `inv.traspaso.cerrado` aplicado en el destino; AC-INV-12 y 13 extremo a extremo con el arnés de dos sucursales; volumen de `inv_existencia_red` (200,000 × 5) | §6.6-6.7, §10; AC-INV-12, 13 | `Modulos/Inventarios/**`; `Pruebas/*/Inventarios/CierreRed*`, `CriteriosLiteralesV1dInventarios*` | IN4 | **Opus**, 2R | cerrar con diferencia sin ajuste; editar un movimiento en vez de compensar |
| **IQ1** | `IConsultasInventario`: `TraspasosAsync`, `EnTransitoAsync`, `DiferenciasDeTraspasoAsync`, `ExistenciaEnRedAsync` | REP-002 §5.2, §6.2 | `Inventarios.Contratos/ConsultasParaReportes.cs`; `Inventarios.Aplicacion/ConsultasInventarioParaReportes.cs`; pruebas `ConsultasRed*` | IN5 | Sonnet | sumar tránsito al disponible; costo sin `cat.costo.consultar` |
| IN6 | Adaptadores de INV a los contratos de SYN (central y sucursal) junto con V1A-INV; prueba con `EscenarioCentral` real | INV-003 §5.3 último punto; SYN-002 §7.2, §8.8 | `Modulos/Inventarios/**`; `Pruebas/Integracion/Inventarios/Sincronizacion*` | SYN-03, SYN-06; D-T01 | Sonnet, 2R | aplicar dos veces cambia saldo |
| **VE1** | Faltante de VEN consume `IExistenciaEnRed` (hay / no hay y fecha; sin precio ni fecha prometida) | FR-VEN-006; INV-003 §5.3 | archivo nuevo en `Ventas.Aplicacion`; su registro; `Pruebas/*/Ventas/ExistenciaEnRed*` | IN1; carril VEN libre | Sonnet | mostrar costo; prometer fecha sin dato |
| **AU1** | Ficha de parte de AUT con existencia de otras sucursales | INV-003 §5.3; AUT → INV | `Modulos/Automotriz/**` (solo la ficha); `Pruebas/*/Automotriz/ExistenciaEnRed*` | IN1; carril AUT libre | Sonnet | mostrar la propia sucursal como «red» |
| **PI1** | Pantallas: solicitudes en red (alta, enviadas y recibidas, cancelar, rechazar), traspaso a sucursal (crear, autorizar, enviar, imprimir) | US-INV-020 | `app/inventarios/solicitud-red*`, `traspaso-red*` (nuevos); `app/inventarios/rutas.ts`, `permisos.ts`; `app/cascaron/menu.ts` | IN3 | Sonnet | — |
| **PI2** | Por recibir y recepción (parcial, daño), cierre con diferencia; consulta de existencia en red con fecha y estado | US-INV-020, 021 | `app/inventarios/traspaso-entrante*`, `recepcion-red*`, `existencia-red*` (nuevos); `app/inventarios/rutas.ts` | IN5; PI1 | Sonnet | — |
| CQ1 | `IConsultasCompras` (compras por proveedor, pendientes de recibir, abiertas) | REP-002 §5.1 | `Compras.Contratos/ConsultasParaReportes.cs` (nuevo) y su implementación | V1-b C4 integrada | Sonnet | incluir orden cancelada en pendientes |
| FQ1 | `IConsultasPorPagar` y antigüedad por pagar y por cobrar (rangos como dato; sin rangos, 422) | §5.1; FR-FIN-005 | `Finanzas.Contratos/ConsultasParaReportes.cs`; su implementación | V1-b F4 integrada; R-T03 | Sonnet, 2R | invertir signo del saldo a favor; rango inventado |
| TQ1 | `IConsultasTaller` indicadores 3-9 y 11 (sin calendario, 422) | §5.3 | `Taller.Contratos/ConsultasParaReportes.cs` (nuevo) y su implementación | E2 cerrado (OC de taller) | Sonnet | divisor cero como 0 |
| MQ1 | Consultas de CRM para REP | §5.4 | según R-T02 | V1-c CR3 | Sonnet | — |
| RP1 | REP: declarar `rep.compras.consultar`, `rep.pagar.consultar`, `rep.crm.consultar` y los dos que faltan; `TablaDeModulos` (rep lee `com`, `tal`, `crm`); reportes §5.1 | §5.1, §6.1, §10 | `Modulos/Reportes/**`; `Pruebas/*/Reportes/ComprasYPorPagar*`; `Pruebas/Arquitectura/Reglas/TablaDeModulos.cs`; `permisos.md` (rep) | CQ1, FQ1; R-T01, B-02 | Sonnet, 2R | sumar devolución dos veces; quitar filtro de sucursal |
| RP2 | Reportes de inventario V1 (§5.2) | §5.2; CP-REP-59, 61 | `Modulos/Reportes/**`; pruebas `InventarioV1*` | RP1; IQ1 | Sonnet | daño contado dos veces |
| RP3 | Indicadores de taller V1 | §5.3; CP-REP-60 | `Modulos/Reportes/**`; pruebas `TallerV1*` | RP2; TQ1 | Sonnet | — |
| RP4 | Indicadores de CRM | §5.4 | `Modulos/Reportes/**`; pruebas `CrmV1*` | RP3; MQ1 | Sonnet | N por omisión |
| RP5 | Consolidado y comparativo en el central, `frescura`; `rep/0003` `rep_resumen_diario` solo si la medición de R-T04 lo pide | §5.5, §7.2; CP-REP-58 | `Modulos/Reportes/**`; `migrations/rep/0003_*` (si aplica); pruebas `Consolidado*` | RP4; SYN-04; IN6; eventos §13.2 | **Opus**, 2R | sumar sucursal atrasada como cero |
| RP6 | Tablero ejecutivo (tarjetas que llaman al mismo método que su reporte; sin umbral no hay alerta) | §5.6 | `Modulos/Reportes/**`; pruebas `Tablero*` | RP5 | Sonnet | segunda definición de una cifra |
| PR1, PR2 | Pantallas de reportes nuevos; tablero | §5 | `app/reportes/**` (archivos nuevos y `rutas.ts`) | RP2; RP6 | Sonnet | — |
| X1 | Criterios literales AC-INV-12 a 14, CP-REP-55 a 61 construibles; demo «solicitar → enviar → recibir con daño → cerrar con ajuste; existencia en red con fecha» | todas | `Pruebas/Integracion/*/CriteriosLiteralesV1d*` (nuevos); `volumen.yml` | lo integrado | Sonnet | — |

Total: 22 (11 para el 19 de diciembre). Las fichas de IN1, IN2 e IN3 están en esta carpeta
(`ficha-IN1.md` a `ficha-IN3.md`); las demás se detallan cuando la anterior del carril esté en revisión.

## Choques revisados

- **`Modulos/Inventarios/**`**: IN1-IN6 e IQ1 en serie. También lo piden V1A-INV (V1-a) y las OC de taller
  que mueven inventario (E2, salida al entregar la pieza). Ninguna IN abre mientras otra iteración tenga
  reserva en `Modulos/Inventarios`.
- **`Inventarios.Contratos`**: lo consumen VEN, COM, AUT, TAL y REP. IN1 solo **agrega** archivos
  (`ExistenciaEnRed.cs`); IQ1 amplía `ConsultasParaReportes.cs` (compila REP: avisar si rompe algo ajeno).
- **`migrations/inv/`**: solo IN1 (`0006`). Si IN3-IN5 necesitan otra, número al integrar y se avisa.
- **`Pruebas/Integracion/Sincronizacion/Central/EscenarioCentral.cs`**: es de IT-406 / carril S. Las IN lo
  **usan**, no lo modifican; si hace falta algo, se pide al carril S.
- **`app/cascaron/menu.ts`**: PI1 contra V1-b (IT-402, IT-405) y V1-c (PC1): uno a la vez.
- **REP:** `TablaDeModulos.cs` y las pruebas de arquitectura solo RP1. `Reportes.Aplicacion` en serie.
- **Con V1-c:** MQ1 y RP4 esperan a CR3; VS1 (V1-c) y VE1 comparten carril VEN: en serie.

## Riesgos

- **Sin flujo de cambios real hasta SYN-06** (D-T01): lo que se demuestre el 19 es con el arnés de dos
  sucursales (el sobre del origen se entrega al aplicador del destino en proceso), no con un central.
- **Tránsito derivable** (D-T06): sumar `en_transito` por evento sin movimiento puede romper
  `inv.saldo.recalcular`; se decide antes de IN3.
- **Volumen** de `inv_existencia_red` (1,000,000 de filas) y frecuencia del evento (T5 de la spec, D-T04).
- Segunda revisión con Opus en IN3, IN4, IN5, IN6, FQ1, RP1 y RP5.

## Advertencias comunes

Las de `docs/propuestas/v1a/iteraciones-propuestas.md`: contadores y huellas como mecánicos permitidos
(`Cuentas*`, `ModulosDeNegocioPruebas`, `RolesDeOrigenPruebas`, `DeclaracionDeTablasPruebas`,
`FoliosDeModulosPruebas` por la serie nueva, `LecturaHistorica*Pruebas`, `CanalDePeticionesPruebas`,
`instalador/pruebas/probar-*` por migraciones y series); carreras con barrera, nunca `Task.Delay`; MySQL
compartido con `SET SESSION`; una base por sucursal simulada, borrada al terminar. Las pruebas
`Integracion.Inventarios.` caen en «inventario y compras» y las de REP en «reportes»: `backend.yml` no se toca.
INV no conoce a SYN ni al giro: nada automotriz en INV.
