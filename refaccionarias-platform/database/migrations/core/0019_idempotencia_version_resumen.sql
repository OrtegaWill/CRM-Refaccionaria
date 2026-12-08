-- IT-450 (DEC-252; SPEC-CORE-002 §6.3, ADR-011): version del resumen del cuerpo de core_idempotencia.
-- 1 = SHA-256 sin sal (lo que habia; las filas existentes quedan en 1 y se siguen reconociendo hasta vencer).
-- 2 = HMAC-SHA256 con una llave derivada de la llave maestra del servidor (fuera de la base).
ALTER TABLE core_idempotencia
  ADD COLUMN version_resumen TINYINT UNSIGNED NOT NULL DEFAULT 1 AFTER resumen_cuerpo,
  ADD CONSTRAINT ck_core_idempotencia_version_resumen CHECK (version_resumen >= 1);
