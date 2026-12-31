-- fis/0011: forma de pago de la factura global por el comprobante mayor (DEC-354, IT-1358). Aditiva: columnas nulas, sin tocar datos.
-- forma_pago_origen: 'regla' si salió del comprobante mayor; 'elegida' si una persona resolvió un empate, con su usuario y momento.
-- global_partes_retenidas: en las globales que sí salieron, las partes del mismo periodo detenidas por un empate, con sus ventas. Las distingue de una venta que llegó tarde.

ALTER TABLE fis_comprobante
  ADD COLUMN forma_pago_origen VARCHAR(10) COLLATE utf8mb4_bin NULL AFTER forma_pago,
  ADD COLUMN forma_pago_elegida_por BINARY(16) NULL AFTER forma_pago_origen,
  ADD COLUMN forma_pago_elegida_en DATETIME(3) NULL AFTER forma_pago_elegida_por,
  ADD COLUMN global_partes_retenidas JSON NULL AFTER parte,
  ADD CONSTRAINT ck_fis_comprobante_forma_pago_origen CHECK (forma_pago_origen IS NULL OR forma_pago_origen IN ('regla', 'elegida'));
