# IT-134 — Revisión, ciclo 1 (revisor, Sonnet, por lectura, 2026-12-04)

**PASA como pruebas, con reservas;** fusionar exige la CI. PI-COM-01 **no** queda cumplido entero (paso 8: la factura no sale en el historial). Débiles: la vigencia solo se busca como texto; el reintento de factura prueba idempotencia, no una clave distinta; PI-COM-07 no revisa `core_idempotencia` ni inyecta `pos.pago`.
