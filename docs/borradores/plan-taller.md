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
3. T5 (teléfono, `diseno-interfaz.md` §3.4): aprobada (DEC-209, D8); falta
   aplicar el texto de SC-025 antes de OC-22.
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
- OC-29 y 30 van en la fila del servidor; 31 a 33, en paralelo; 33 antes de 11.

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
| 11 | Autorización, reservas, cargo por diagnóstico | 10, 33 | versión no vigente; reservar rechazadas; salida al autorizar; recalcular con catálogo vivo; autorizar sin evidencia |
| 12 | Solicitar, entregar, devolver; también sin INV | 11 | quitar `FOR UPDATE`; invertir `reponer`; dañada a vendible; devolver de más |
| 13 | Complementario y corrección | 12 | liberar reserva ajena; regresar a `presupuestada` |
| 14 | Sustitución y tarea de reservas | 13 | heredar con precio mayor; no descontar la original |
| 15 | Actividades, tramos, incidencias | 12 | quitar llave de actividad en curso; terminar con pendiente |
| 16 | Cancelar y consumo no cobrado | 15 | no liberar reservas; consumo sin clasificar; saltar el 428 |
| 17 | Control de calidad | 15 | no contar la última ronda; revisor solo contra asignados vigentes |
| 18 | Cierre y nuevo cierre | 14–17 | cobrar lo autorizado y no lo consumido; documento antes de verificar; quitar bloqueo y llave única |
| 19 | Crédito, entrega, garantías, reingreso | 18 | entregar con saldo sin 428; garantía por un día; reingreso sin tope |
| 20 | Tablero y expediente | 11 | consulta por tarjeta; más de 2 s con 20,000 órdenes |
| 29 | Fuentes de seguimiento para CRM (SPEC-TAL-005 §5.1) | 11, 13 | quitar el filtro de sucursal; listar versiones reemplazadas |
| 30 | `IConsultasTaller` (SPEC-TAL-005 §5.2) | 19 | quitar el filtro de sucursal; contar dos veces una orden que vuelve a `terminada`; dividir entre cero |

De otros módulos (DEC-209), cada una reserva el suyo:

| OC | Contenido | Módulo | Depende | Mutaciones que deben morir |
|---|---|---|---|---|
| 31 | US-CRM-004, sin tareas automáticas (D19) | CRM | 29 | ofrecer la fuente sin permiso o ver lo ajeno |
| 32 | US-REP-005 y panel | REP e interfaz | 30 | mostrar cero cuando no hay denominador |
| 33 | Habilitar el tipo «concepto» (US-CAT-006, CP-CAT-53; D20). Se lanza antes de 11 | CAT | levantar DEC-182 | que vender un concepto genere movimiento de inventario |

Pantallas (`app/taller/<área>/`):

| OC | Contenido | Depende |
|---|---|---|
| 22 | Recepción, ficha, configuración, bandera apagada; `app.routes.ts`, entornos, secciones. Un archivo por pestaña y un servicio de API por área | 06, T5 |
| 23 | Diagnóstico, presupuesto y firma | 13, 22 |
| 24 | Surtido, devolución y cancelar | 14, 16, 22 |
| 25 | Mis trabajos, técnicos y bahías | 15, 22 |
| 26 | Calidad, cierre, entrega; anticipo en caja | 19, 22 |
| 27 | Tablero y expediente | 20, 22 |
| 28 | PI-TAL-01 a 11, recorridos y demo de E2 | todas salvo 21 (incluye 29 a 33) |

## Preguntas

- Dueño: D4 a D22 contestadas con las recomendaciones (DEC-209; SC-025).
  Sigue pendiente el plazo de conservación de fotografías y firmas
  (asesoría legal, D7). Antes de OC-22 se aplica el texto de D8 a
  `diseno-interfaz.md` §3.4.
- Cliente (`docs/cuestionario-taller.md`, sin respuestas): la 6 (citas)
  detiene OC-21; convienen antes la 7, 9, 15, 18, 19, 24 y 4.
