# IT-313 — Revisión (venta de mostrador, DEC-170), ciclo 1 de 2

**Veredicto: PASA** (commits 7c75cbe1, 6726facc, e7ce56a1; base IT-294 ya revisada).

- **Reserva:** PASA. Solo `ventas/venta-mostrador.ts` y spec, `credito/estado-cuenta.ts` y spec, y la ficha.
- **A1:** PASA. Con 409 `ven.cotizacion.ya_creada` ya no se llama a `alGuardarCotizacion`; el ticket se conserva con aviso y folio (`venta-mostrador.ts:1464-1471`). Prueba `venta-mostrador.spec.ts` «SPEC-VEN-002 (A1)».
- **A2:** PASA. `guardandoCotizacion` en `puedeGuardarCotizacion` (`:1405`), `motivoSinCobro` (`:826`) y el efecto de congelado (`:907`).
- **Ticket nunca trabado:** PASA. `try/finally` (`:1431-1435`) apaga la señal en éxito, error, excepción y ticket cambiado; el efecto recalcula `congelado` por fase. Probado: error de red vuelve a editar y repite con la misma clave.
- **Escáner:** PASA. El campo sigue habilitado durante el guardado (`:257`); Enter va a `noAgregados` con aviso visible (`:1156-1162`, `:265-270`), que sobrevive al vaciado por éxito; las sugerencias en camino se descartan (`numeroDeBusqueda++`). «Agregar» de sugerencia queda deshabilitado, visible.
- **Clave y sonda H8:** PASA. El cuerpo y `intentoDeCotizacion.ejecutar` no cambian; el diff no toca el controlador ni la sonda; prueba de misma `Idempotency-Key` tras error.
- **E1:** PASA. `descartarConsulta` (`estado-cuenta.ts:258-264`): `numero++`, estado, error, cargando y fallo de impresión en limpio.
- **Pruebas filtradas** (venta-mostrador y estado-cuenta): 2/2 archivos en verde.
- **Mutaciones:** M1 `ya_creada` vuelve a dar por guardada: muere (prueba A1). M2 quitar el aviso de lo leído durante el guardado: muere (prueba A2). M3 quitar `numero++` en E1: muere (3 pruebas).
- **Menores (no bloquean):** el texto genérico de `ya_creada` en `bibliotecas/nucleo/ventas/cotizaciones.mensajes.ts` sigue igual (fuera de reserva); corregir obliga a cancelar el ticket. Se cambiaron dos `capa().querySelector` por `document.querySelector` en pruebas previas (más estricto, sin pérdida). El camino `core.version_obsoleta` con ticket congelado no tiene prueba propia (lectura: `cargarParaEditar` → `limpiar` descongela).
- **No verificado aquí:** batería completa, lint, formato y build: CI. Servidor con carga > 8: solo corridas filtradas con candado.
- Limpieza: sin procesos ni contenedores propios (quedan `ng test` de otras carpetas, ajenos).
