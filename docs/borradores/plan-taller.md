# Taller: plan listo para lanzar desde OC-06

Borrador preparado el 2026-12-04. **No autoriza programar:** DEC-182 sigue
vigente y solo una decisión nueva del dueño del producto la levanta.

Ya integrado: OC-01 a OC-05 y K12 (contratos K1 a K12). No existen todavía
`Modulos/Taller`, `database/migrations/tal` ni `app/taller`.

## Antes de lanzar

1. Decisión del dueño que levante DEC-182.
2. Solicitud de cambio documental (T7 de SPEC-TAL-001, T2–T6 de 002, T10 de
   003, T5 de 004): 4 permisos y 3 roles en `permisos.md`; borradores que no
   viajan en `catalogo-api.md` §7; modelo físico, diccionario y catálogo de
   tablas.
3. T5 (teléfono, `diseno-interfaz.md` §3.4): cambio visible, lo aprueba el
   dueño; bloquea OC-22.
4. Del coordinador (se informan): copia propia de `IIntegracionOpcional`;
   `aut` también en la PC Taller; letra `S` para el folio `tal.orden`; `tal`
   en Almacén y Caja (una sola migración de SYN); borradores sin tocar en 30
   días se borran.

## Carriles

- Servidor (un programador, en fila): 06 → 19. OC-20 tras OC-11; OC-16 y 17
  intercambiables; OC-21 solo si el cliente usa citas.
- Pantallas (otro): OC-22 tras OC-06 y T5; luego OC-23 a 27, dos a la vez.
- Al final: OC-28. Ruta crítica: 06–14, 18, 19, 28.
- Todas son complejas (DEC-104); revisión según DEC-098.

## Iteraciones

Servidor: reservan `Modulos/Taller/**`, `Pruebas/*/Taller/**` y su migración
`tal/000N` (el número lo fija el orden de integración).

| OC | Contenido | Depende | Mutaciones que deben morir |
|---|---|---|---|
| 06 | Módulo, 8 permisos y roles, tabla B de estados, folios, tipos de PC. Además reserva `core/0015`, `syn/0009`, `SeriesDeFolio.cs`, solución, `ModulosDeSucursal.cs`, anfitrión, cuentas de BD y csproj de pruebas | pasos 1 y 2 | transición fuera de tabla; estado asignado fuera de `CambiarEstado`; editar `tal_orden_evento`; quitar `sucursal_id` |
| 07 | Abrir, recepción, borradores, listas, aceptación, archivos, PDF | 06 | folio antes de validar; no comparar huella; archivo de otra orden |
| 08 | Técnicos, bahías, asignación, visibilidad | 07 | sin filtro por asignación o alcance |
| 09 | Hallazgos y líneas con `ICalculoPorOrigen` | 08 | sumar descuentos |
| 10 | Enviar presupuesto, versiones, impresión | 09 | `<` por `<=` en precio mínimo; vencimiento con fecha UTC |
| 11 | Autorización, reservas, cargo por diagnóstico | 10 | versión no vigente; reservar rechazadas; salida al autorizar; recalcular con catálogo vivo; autorizar sin evidencia |
| 12 | Solicitar, entregar, devolver; también sin INV | 11 | quitar `FOR UPDATE`; invertir `reponer`; dañada a vendible; devolver de más |
| 13 | Complementario y corrección | 12 | liberar reserva ajena; regresar a `presupuestada` |
| 14 | Sustitución y tarea de reservas | 13 | heredar con precio mayor; no descontar la original |
| 15 | Actividades, tramos, incidencias | 12 | quitar llave de actividad en curso; terminar con pendiente |
| 16 | Cancelar y consumo no cobrado | 15 | no liberar reservas; consumo sin clasificar; saltar el 428 |
| 17 | Control de calidad | 15 | no contar la última ronda; revisor solo contra asignados vigentes |
| 18 | Cierre y nuevo cierre | 14–17 | cobrar lo autorizado y no lo consumido; documento antes de verificar; quitar bloqueo y llave única |
| 19 | Crédito, entrega, garantías, reingreso | 18 | entregar con saldo sin 428; garantía por un día; reingreso sin tope |
| 20 | Tablero y expediente | 11 | consulta por tarjeta; más de 2 s con 20,000 órdenes |

Pantallas (`app/taller/<área>/`):

| OC | Contenido | Depende |
|---|---|---|
| 22 | Recepción, ficha, configuración, bandera apagada; `app.routes.ts`, entornos, secciones. Un archivo por pestaña y un servicio de API por área | 06, T5 |
| 23 | Diagnóstico, presupuesto y firma | 13, 22 |
| 24 | Surtido, devolución y cancelar | 14, 16, 22 |
| 25 | Mis trabajos, técnicos y bahías | 15, 22 |
| 26 | Calidad, cierre, entrega; anticipo en caja | 19, 22 |
| 27 | Tablero y expediente | 20, 22 |
| 28 | PI-TAL-01 a 11, recorridos y demo de E2 | todas salvo 21 |

## Preguntas pendientes

- Dueño (confirmar cada recomendación del anexo antes de la iteración):
  D4 (OC-07), D9 (09), D10 (11), D12 (12), D11 (13), D13 (14), D5, D6, D14
  (16), D15, D16 (18), D8/T5 (22), D7 (puesta en marcha).
- Cliente (`docs/cuestionario-taller.md`, sin respuestas): la 6 (citas)
  detiene OC-21; convienen antes la 7, 9, 15, 18, 19, 24 y 4.
