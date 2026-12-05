# IT-281 — Revisión (2026-12-05)

**Veredicto: PASA.** Commits `6d813d2f` y `6c3f1e02` sobre la base de IT-260. Revisión por lectura: sin compilar ni correr pruebas; la ejecución (12/12 y la mutación del importe) es la que reporta el programador y la confirma la CI.

- Exclusividad: prueba de saldos iniciales, `Modulos/Finanzas/LEEME.md` y la ficha; producción sin cambios.
- T1: la prueba afirma estado, tipo, acción, importe, unidad, límite y motivo del 428, y `documentoTipo`, `documentoId` y valor en la solicitud guardada, para carga (2853.25) y partida (2417.63). Con límite de tiempo.
- T2: detención correcta. `Finanzas.Aplicacion/SaldosIniciales.cs:1058` solo busca la repetida en `fin_saldo_inicial_partida`; corregirlo pide migración. Queda abierta para el coordinador.
- T3 y T4: ya en la base (SPEC-FIN-001 §14 y §5.1; `finanzas.tipos.ts:71`).

## `documentoTipo` y `documentoId` en el 428: corregir la especificación

- Contrato general: SPEC-CORE-002 §5.1 y `catalogo-api.md` §1 definen el cuerpo sin esos campos; solo los trae `GET /core/autorizaciones/{id}`.
- El servidor lo cumple para todos los módulos (`Anfitrion.Sucursal/Errores/ManejoErroresMiddleware.cs:75-87`; reservado, DEC-153, en `:60-70`) y el tipo `SolicitudDeAutorizacion` de las pantallas tampoco los declara.
- Cambiar el código tocaría el contrato común sin necesidad: la autorización ya queda ligada al documento en la solicitud guardada.
- Precisar SPEC-FIN-001 §14.4 (línea 354) y §5.1 (líneas 78 y 108): esos datos son de la solicitud, no del cuerpo del 428. SPEC-VEN-003 (líneas 80 y 106) usa la misma redacción. De paso, el ejemplo de `catalogo-api.md` §1 no muestra `unidad`, `descripcion` ni `detalles`.
