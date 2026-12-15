-- syn/0021: entrega y cancelacion de las ordenes del central (SPEC-SYN-003 §6, fila Ordenes; SPEC-SYN-002 §10; IT-656).
-- Central: entregada_en es la hora del primer latido que incluyo la orden en su respuesta (se escribe en la misma transaccion del latido; si la
-- respuesta se pierde, cuenta como entregada, D1). Nula: ningun latido la ha llevado y el portal aun puede cancelarla.
-- cancelada: la cancelo el portal antes de entregarse. Es solo del central: la sucursal nunca la recibe ni la contesta.

ALTER TABLE syn_orden
  ADD COLUMN entregada_en DATETIME(3) NULL,
  DROP CHECK ck_syn_orden_estado;

ALTER TABLE syn_orden
  ADD CONSTRAINT ck_syn_orden_estado CHECK (estado IN ('pendiente', 'ejecutada', 'rechazada', 'vencida', 'cancelada'));
