# IT-152 — Revisión, ciclo 1 (revisor, Opus, por lectura, 2026-12-04)

**PASA**; fusionar exige la CI. Deuda registrada: verificar (`VerificarComprobante.cs:41`) y resolver (`ResolverComprobante.cs:151`) bloquean primero el sustituto y pueden cruzarse con cancelar (interbloqueo con reversión completa, cubierto por el reintento); ficha propia.
