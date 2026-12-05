# IT-250 — Revisión corta (2026-12-04)

**Veredicto: PASA.** Sin bloqueantes. Revisado `d90b7878..72e4c77a`, por lectura.

- **Traído de IT-244:** `git range-diff da6e55a8~1..ba310a18 67513d69~1..38f16e15`: 9 de 10 commits idénticos; el de formato (`62b93bfd`) solo omite `comun/llamar-api.spec.ts`. El merge `f9d28914` trae lo de main (IT-232 y documentos).
- **Sin H8:** `950fdd74`, el ciclo 2 y la corrección final no están en la rama. `llamar-api.ts` y los `*.servicio.ts` no cambian; las líneas agregadas no traen plazo ni vencimiento.
- **Reserva:** los 12 archivos de pantallas están en `ventas/`, dentro de la reserva de H3-H6 y H9-H12; más la ficha.
- **H3 sin plazo:** seguro. `turno-dialogos.ts:713-722` solo consulta con `sin-red`, `servidor` o corte ya registrado; `comoQuedo` (`:747-773`) reenvía solo con el turno leído `cerrado`, con el mismo cuerpo y `corteId`. `corteId` (`:657`) no se regenera, así que no habilita un corte nuevo. El código es el ya revisado en `dab71dd9` (comprobación 4 de la segunda revisión).

## Menores

- Sin H8, una petición que nunca contesta deja sin poder cerrar el diálogo o panel que ahora se guarda (`turno-dialogos.ts:471-472`, H11; H6 en el panel del documento) hasta recargar. En H3, lo mismo si se cuelga la consulta del turno (`:755`). Queda para IT-251.
- Sigue el menor anterior: en `devolucion-panel.ts` (`conCaptura`), elegir solo motivo o destino cierra sin preguntar.

## No verificado

- No se compiló ni se corrieron pruebas o mutaciones (encargo sin compilar). Las 429 pruebas, lint, compilación y 3 mutaciones son del reporte del programador. No se fusiona sin CI en verde (Linux y Windows).

Limpieza: sin procesos ni contenedores propios.
