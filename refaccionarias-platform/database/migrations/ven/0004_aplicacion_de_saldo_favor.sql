-- ven/0004: aplicar el saldo a favor del cliente a un documento (SPEC-VEN-003 §5.1; IT-050 parte 2). La aplicacion se anota en la misma tabla que los pagos y los
-- reembolsos aplicados (llave primaria = aplicacionId, que impide repetirla aunque cambie la clave de idempotencia); solo se amplia el tipo permitido.
ALTER TABLE ven_documento_pago_aplicado DROP CHECK ck_ven_documento_pago_aplicado_tipo;
ALTER TABLE ven_documento_pago_aplicado ADD CONSTRAINT ck_ven_documento_pago_aplicado_tipo CHECK (tipo IN ('pago', 'reembolso', 'saldoFavor'));
