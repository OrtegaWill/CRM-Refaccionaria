# IT-248 — Segunda revisión (DEC-170, permisos)

**Revisor, 2026-12-04. Veredicto: PASA.** Solo lectura, sin compilar; commits propios de IT-248 (f90bd7e3, 4f25d271, 8260b566, 96755a02 y el de 89283a91).

1. PASA — `GET /core/bitacora` es el único lector HTTP de `core_bitacora` (`RutasTransversales.cs:34`). Oculta `margenMinimo` en todas las entidades y `porcentaje` solo en `cat_margen_minimo` (`CatalogoModulo.cs:22-24`), en valores anteriores y nuevos y en cualquier nivel (`Bitacora.cs:130-131, 140-143`). La entidad sale de `b.entidad`, la columna 5 (`Bitacora.cs:120`).
2. PASA — El otro lector, `IConsultaDeHistorial` (`ConsultasParaModulos.cs:45`), solo lo usa el historial de conceptos, con la entidad fija `cat_concepto` (`Conceptos.cs:817`). Ahí no se anota el margen.
3. PASA — Lectura directa: `GET /cat/margenes-minimos` exige `cat.costo.consultar` (`RutasDeConceptos.cs:37`) y `FijarAsync` lo vuelve a comprobar (`MargenYEquivalencias.cs:45`).
4. PASA — Eventos: fijar el margen no publica eventos (no llama a `EventoAsync`). Las autorizaciones no llevan margen (`Autorizaciones.cs:31-65`; `ListasYPrecios.cs:371`). Las advertencias de precio solo salen con `verCosto` y no dicen la cifra (`ListasYPrecios.cs:388, 598`).
5. PASA — Exportaciones: REP no tiene ningún reporte sobre la bitácora. `ventas-bajo-margen` no muestra el mínimo (`ReportesDeMargenes.cs:61`).
6. PASA — El acotado por entidad no oculta de más. `porcentaje` de `ven_regla_descuento` (`ReglasDeDescuento.cs:199`) se sigue entregando; lo comprueba `BitacoraCostosPruebas.cs:111`. Ningún módulo fuera de CAT usa el nombre `margenMinimo`.
7. PASA — No oculta de menos: el permiso se evalúa por cada declaración y el filtro por cada fila (`Bitacora.cs:109-116`). Con `entidad=` en la consulta se aplica el mismo filtro. `costoReferencia` sigue declarado sin entidad.
8. PASA — Pruebas. Visible con el permiso y oculto sin él, en alta y en cambio, en los dos lados (`BitacoraCostosPruebas.cs:48-77`). Los registros anteriores con `porcentaje` quedan ocultos y su cifra no aparece en el texto (`:83-115`). Las mutaciones «quitar la declaración» y «quitar el filtro por entidad» las detectan estas aserciones.
9. Observación, no bloquea: 96755a02 cambia SPEC-CORE-002 §9, que estaba fuera de la reserva del programador. La ampliación de la ficha atribuye esa enmienda al coordinador: que el coordinador confirme que es suya.

Limpieza: sin procesos ni contenedores propios (no se levantó nada).
