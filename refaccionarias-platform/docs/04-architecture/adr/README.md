# Registro de decisiones de arquitectura (ADR)

Fase 3 — 2026-11-29

Los trece primeros ADR están en estado **Aceptado** desde el 2026-11-30 (DEC-059). ADR-014 está **Aceptado** desde el 2026-11-30 (DEC-066). ADR-015 está **Aceptado** desde el 2026-12-06 (Ortega, DEC-243; SC-035). ADR-018 está **Aceptado** desde el 2026-12-23 (DEC-315) y enmienda ADR-016 puntos 1, 2, 4 y 6. ADR-016 no se edita. Un ADR aceptado no se edita: se reemplaza con uno nuevo que lo cita (`10-sdd/control-cambios.md`).

| ADR | Decisión | Depende de la decisión |
|---|---|---|
| [ADR-001](ADR-001-monolito-modular.md) | Monolito modular como arquitectura de aplicación | — |
| [ADR-002](ADR-002-stack-unico.md) | Un solo stack y un solo código para sucursal y central | DEC-037 |
| [ADR-003](ADR-003-mysql-por-sucursal.md) | MySQL 8 como único motor, una base por sucursal | DEC-042 |
| [ADR-004](ADR-004-identificador-global.md) | Identificador global como llave primaria | — |
| [ADR-005](ADR-005-comunicacion-entre-modulos.md) | Comunicación entre módulos: contratos en proceso y eventos | — |
| [ADR-006](ADR-006-inventario-libro-movimientos.md) | Inventario como libro de movimientos, con saldo materializado y reservas por documento | — |
| [ADR-007](ADR-007-orden-consumo-documento.md) | Orden de servicio, consumo de inventario y documento comercial como objetos separados | DEC-050, DEC-051 |
| [ADR-008](ADR-008-tercero-unico-unidad-generica.md) | Tercero único con roles y unidad genérica del cliente | DEC-054 |
| [ADR-009](ADR-009-sincronizacion-eventos.md) | Sincronización por bandeja de salida y eventos, con dueño único del dato | — |
| [ADR-010](ADR-010-identidad-usuario-dispositivo.md) | Doble identidad por petición: usuario y dispositivo, con enrolamiento local | DEC-038 |
| [ADR-011](ADR-011-idempotencia-concurrencia.md) | Idempotencia y control de concurrencia | — |
| [ADR-012](ADR-012-offline-nivel-1.md) | Operación sin conexión de nivel 1; la terminal no guarda datos de negocio | DEC-038 |
| [ADR-013](ADR-013-localizacion-fiscal.md) | Lo fiscal como módulo de localización con adaptador de PAC | — |
| [ADR-014](ADR-014-acceso-datos-migraciones.md) | Acceso a datos y migraciones: ORM y proveedor, contextos y transacción, identificador en 16 bytes, migraciones de todos los módulos, arranque sin migrar, serie de MySQL | DEC-061, DEC-062, DEC-066 |
| [ADR-015](ADR-015-modo-emergencia-central.md) | Modo emergencia: con el servidor de la sucursal caído y con internet, se vende de contado contra el central, con un solo escritor a la vez y conciliación al volver. Sustituye en ADR-012 solo la frase que dejaba el modo emergencia fuera del producto | DEC-093, DEC-243 |
| [ADR-016](ADR-016-terminal-con-par-de-claves.md) | Terminal autorizada por par de claves, con validación continua | DEC-094, DEC-095 |
| [ADR-017](ADR-017-historia-de-e1-por-linea-base.md) | La historia de E1 sube al central por línea base, no por eventos; complementa ADR-009 | DEC-241 |
| [ADR-018](ADR-018-autorizacion-por-equipo-fisico.md) | Equipo autorizado por certificado del sistema operativo y huella en el servidor; enmienda ADR-016 puntos 1, 2, 4 y 6 | DEC-314, DEC-315, DEC-316 |
