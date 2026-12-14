-- ter/0004: marca «exige unidad» en las condiciones de cliente (SPEC-VEN-004 §4; US-VEN-030a; IT-598).
-- Con la marca, VEN no confirma una venta del cliente sin unidad (ven.unidad.requerida). Es un dato del cliente: VEN lo lee por el contrato
-- CondicionesDeCliente de TER, nunca de esta tabla.
ALTER TABLE ter_condicion_cliente
  ADD COLUMN exige_unidad TINYINT NOT NULL DEFAULT 0 AFTER vendedor_id;
