-- SPEC-FIS-002 §4 (IT-415, FX2): cambios aditivos para un proveedor que sella (modo «sella el proveedor») y para la consulta antes de reenviar (§6.2.1).
-- 'solicitud': el cuerpo de la solicitud al proveedor se guarda una vez con su SHA-256 para que un reenvio mande los mismos bytes (T-H2).
ALTER TABLE fis_comprobante_xml
  DROP CHECK ck_fis_comprobante_xml_tipo,
  ADD CONSTRAINT ck_fis_comprobante_xml_tipo CHECK (tipo IN ('sellado', 'solicitud', 'timbrado', 'acuse', 'noReconocido'));

-- Id opaco del recurso en el proveedor (T-H5), guardado en cuanto llega; con el se consulta antes de reenviar y se cancela. Largo: pendiente de dato (se fija con el sandbox).
ALTER TABLE fis_comprobante
  ADD COLUMN proveedor_documento_id VARCHAR(64) COLLATE utf8mb4_bin NULL AFTER proveedor;

-- Hora del primer envio con la clave de idempotencia vigente; se limpia al volver a armar (clave nueva). Mide la vigencia de la clave en el proveedor (§6.2.1).
ALTER TABLE fis_cola
  ADD COLUMN clave_primer_envio_en DATETIME(3) NULL AFTER enviado_en;
