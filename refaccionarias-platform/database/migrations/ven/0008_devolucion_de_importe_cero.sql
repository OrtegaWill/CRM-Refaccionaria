-- ven/0008: una devolucion puede valer 0.00 (SPEC-VEN-003 §5.1, DEC-179; IT-069). Con lineas a seis decimales y el total a centavos, la devolucion que agota el documento
-- vale exactamente total - devuelto, y puede ser cero: la pieza regresa sin dinero ni saldo a favor. Solo se relaja importe > 0 a importe >= 0; lo demas no cambia.
ALTER TABLE ven_devolucion DROP CHECK ck_ven_devolucion_importes;
ALTER TABLE ven_devolucion ADD CONSTRAINT ck_ven_devolucion_importes CHECK (importe >= 0 AND importe_saldo_pendiente >= 0 AND importe_credito >= 0 AND importe_caja >= 0
  AND importe_saldo_favor_aplicado >= 0 AND importe_anticipos >= 0 AND importe_reembolsado >= 0 AND importe_saldo_favor >= 0);
