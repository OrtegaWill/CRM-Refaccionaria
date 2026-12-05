# IT-244 — Revisión acotada (ciclo 1 de 2, 2026-12-04)

**Veredicto: PASA.** Sin bloqueantes. Revisado `138792e6..dab71dd9`, por lectura.

- **Reserva:** los 19 archivos están en la reserva o su ampliación (más esta ficha). Sin cruce con lo que IT-236 sumó después (merge de main).
- **H3** (`turno-dialogos.ts`, `comoQuedo`): el reenvío usa mismo `corteId` y cuerpo; el servidor rechaza el `corteId` repetido (`Cortes.cs:277-289`) y devuelve el corte solo a quien lo hizo. Prueba: dos casos H3.
- **H4, H5, H6, H9 a H12:** cada uno con prueba en `ventas/auditoria-pos-244.spec.ts` que ejerce el caso.
- **H8:** plazo por petición en los cinco servicios, pasa por los interceptores; vencido es `sin-red` también con estado 200 o 422. Prueba: `comun/llamar-api.spec.ts`.
- **Mutaciones de la ficha** (juzgadas por lectura contra las aserciones, no ejecutadas): vencimiento como rechazo, la mata `llamar-api.spec.ts` (clase `sin-red`); devolver sin pagos, H5 (`disabled` antes de que lleguen); cerrar sin preguntar, H6 y H11 («Salir y descartar»); error como vacío, H4 (`data-sin-movimientos`, «No hay ventas en espera»).

## Menores

- `bibliotecas/nucleo/finanzas/finanzas.servicio.ts:45`: abonos sigue sin plazo (fuera de reserva; ya anotado en la ficha). Conviene encargarlo: es dinero.
- `devolucion-panel.ts:623` (`conCaptura`): elegir solo motivo o destino, sin cantidad ni observaciones, cierra sin preguntar.

## No verificado

- No se compiló ni se corrieron pruebas o mutaciones (encargo sin compilar; carga del servidor 14.6). Las 560 pruebas, lint, compilación y las 4 mutaciones son del reporte del programador.
- La rama no está subida ni tiene pull request: no se fusiona sin CI en verde (Linux y Windows).

Limpieza: sin procesos ni contenedores propios.
