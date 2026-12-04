# IT-100 — Revisión, ciclo 1 (revisor, Opus, por lectura, 2026-12-03)

**PASA** por lectura; fusionar exige la CI en verde. Precisiones: un anticipo cobrado antes de `pos/0006` no tiene comprobante (404; la pantalla debe mostrarlo bien); la respuesta trae `caja` y `cajero`, no `turnoId`. Pendiente menor: que `AnticipoRecibido` devuelva nombre del cliente y moneda (hoy se releen todos los anticipos del cliente dentro del cobro); entra en IT-102. Mutaciones que deben morir: quitar `sucursal_id` (`Anticipos.cs:91`) y `GuardarAsync` (`:117`).
