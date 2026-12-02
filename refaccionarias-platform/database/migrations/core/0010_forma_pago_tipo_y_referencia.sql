-- core/0010: tipo y referencia obligatoria de la forma de pago (SPEC-POS-001 duda T1, IT-044). POS necesita saber cuál forma es efectivo (cambio y efectivo
-- esperado del corte) y cuál exige la referencia de la terminal bancaria. Las formas que ya existen quedan sin tipo (se tratan como «otro») y sin referencia
-- obligatoria: los valores reales los da el negocio, no se siembra ninguno.
ALTER TABLE core_forma_pago
  ADD COLUMN tipo VARCHAR(12) NULL AFTER descripcion,
  ADD COLUMN requiere_referencia TINYINT(1) NOT NULL DEFAULT 0 AFTER tipo,
  ADD CONSTRAINT ck_core_forma_pago_tipo CHECK (tipo IS NULL OR tipo IN ('efectivo', 'electronico', 'otro')),
  ADD CONSTRAINT ck_core_forma_pago_requiere_referencia CHECK (requiere_referencia IN (0, 1));

-- Los tres valores de prueba que sembró core/0005 (los reales los da el negocio, SPEC-POS-001 duda N2): el efectivo es efectivo y las otras dos son electrónicas con
-- referencia de la terminal. Sin esto una instalación nueva no tendría ninguna forma de efectivo y la caja no podría dar cambio.
UPDATE core_forma_pago SET tipo = 'efectivo', requiere_referencia = 0 WHERE id = UUID_TO_BIN('00000000-0000-7000-8000-000000d20001');
UPDATE core_forma_pago SET tipo = 'electronico', requiere_referencia = 1 WHERE id IN (UUID_TO_BIN('00000000-0000-7000-8000-000000d20002'), UUID_TO_BIN('00000000-0000-7000-8000-000000d20003'));
