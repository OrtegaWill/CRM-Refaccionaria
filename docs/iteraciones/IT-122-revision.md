# IT-122 — Revisión (revisor, Opus, por lectura, 2026-12-04)

**Ciclo 1: FALLA.** `DescartarComprobante.cs:79-92` bloquea `fis_cola` y después `fis_comprobante`, al revés que el anotar de la cola y que resolver: un bloqueo mutuo puede perder la respuesta del PAC. Menor: la entrada no se toma por secuencia. Lo demás pasa. El «cuelgue» local es duración (la integración Fiscal ya no cabe en 560 s). Decisión del coordinador (DEC-190): `verificar` exige `version`, por confirmar. En corrección.
