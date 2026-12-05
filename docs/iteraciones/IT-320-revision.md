# IT-320 — Revisión (dinero, DEC-170; cubre la acotada)

**Veredicto: FALLA solo por exclusividad (reserva); lo técnico PASA.** Revisor, 2026-12-05, commit `8504b6df`.

- FALLA exclusividad: `app/credito/LEEME.md` no está en la reserva de la ficha (`IT-320.md:13`, `abono*`, `abonos.*`) ni en `docs/estado.md:16`. Rige L53/L63: basta con que el coordinador amplíe la reserva a ese LEEME (libre; ninguna iteración abierta lo tiene); no hace falta cambio de código.
- PASA criterios H1: el aviso sale en el formulario (`abono-formulario.ts:162-164`) y entra por el evento `storage` (`:287`); pruebas `abono-formulario.spec.ts:525-625`.
- PASA no bloquea: «Cobrar abono» habilitado y el cobro sale con otro documento y otra clave (`spec:568-576`).
- PASA no toca clave ni sonda H8: no consulta `pagos/pg-otra`, el diario queda igual (`spec:565-566`); `revisarOtraPestana` solo lee (`ts:459-474`); la recuperación de `cobrosSinResolver` no cambió (`ts:429`).
- PASA sin falso positivo permanente: se quita al resolverse la entrada (`spec:596-598`), al cambiar de persona (`spec:612-624`) y al reabrir (`ts:407`); una entrada ya vencida al abrir no avisa (solo entra si late, `ts:462`). Persiste mientras el formulario siga abierto con una entrada huérfana: es intencional y se va al reabrir.
- PASA texto veraz (`ts:65-66`): dice «un abono», no «del mismo cliente» («si es el mismo, se cobraría dos veces»); la espera de minutos coincide con H2 (180 s).
- PASA filtros: ventas y abonos de otra persona no avisan (`spec:601-610`).
- PASA seguridad: sin datos sensibles ni entradas nuevas; usuario de la sesión; sin secretos ni datos reales.
- PASA alcance: H2 solo diagnosticado; Venta (A8) sin cambios.
- PASA regresión: main avanzó (`c8702452`) solo en `compras/`, sin cruce con `credito/`; la CI hará el rebase y la batería.
- Pruebas: `ng test --include app/credito/abono-formulario.spec.ts` en copia propia, con `flock pruebas.lock` y `timeout 600`: 28/28 (carga 12.8: sin batería completa).
- M1 (quitar el escucha `window:storage`): muere (1 falla, `spec:589`).
- M2 (quitar `|| avisados.has`, persistencia del aviso): muere.
- M3 (quitar el filtro `tipo === 'abono'`): muere.
- Limpieza: sin procesos ni contenedores propios.
