-- core/0007: una sola solicitud pendiente por persona, acción, documento, valor y unidad (SPEC-CORE-002 §5.1, DEC-125; IT-028).
-- Dos peticiones iguales a la vez crearían dos solicitudes pendientes: la garantía vive en la base. clave_pendiente es una columna generada
-- que vale la huella de esos datos mientras la solicitud está pendiente y NULL cuando deja de estarlo; un índice único admite varios NULL,
-- así que solo compiten las pendientes. Una pendiente que venció sigue «pendiente» en la fila hasta que alguien la marca: quien pide otra
-- la marca antes como «vencida» (la aplicación lo hace en la misma transacción), de modo que no impide una nueva.
-- Antes de crear el índice, si hubiera pendientes repetidas se conserva la más antigua y las demás pasan a «vencida».
UPDATE core_autorizacion a
  JOIN core_autorizacion b
    ON b.estado = 'pendiente' AND b.id <> a.id
   AND b.empresa_id = a.empresa_id AND b.sucursal_id = a.sucursal_id AND b.solicitante_id = a.solicitante_id
   AND b.accion = a.accion AND b.documento_tipo = a.documento_tipo AND b.documento_id = a.documento_id
   AND b.unidad = a.unidad AND b.valor_solicitado <=> a.valor_solicitado
   AND (b.solicitada_en < a.solicitada_en OR (b.solicitada_en = a.solicitada_en AND b.id < a.id))
  SET a.estado = 'vencida', a.version = a.version + 1
  WHERE a.estado = 'pendiente';

ALTER TABLE core_autorizacion
  ADD COLUMN clave_pendiente BINARY(32) GENERATED ALWAYS AS (
    CASE WHEN estado = 'pendiente'
      THEN UNHEX(SHA2(CONCAT_WS('|', HEX(empresa_id), HEX(sucursal_id), HEX(solicitante_id), accion, documento_tipo, HEX(documento_id), IFNULL(valor_solicitado, ''), unidad), 256))
      ELSE NULL END) VIRTUAL,
  ADD CONSTRAINT uq_core_autorizacion_clave_pendiente UNIQUE (clave_pendiente);
