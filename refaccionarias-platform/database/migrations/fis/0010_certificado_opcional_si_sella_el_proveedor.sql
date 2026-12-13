-- IT-594 (SPEC-FIS-002 §6.1, DEC-271): cuando sella el proveedor, el CSD vive en el proveedor y no se exige certificado local activo.
-- El comprobante guarda el certificado solo si se selló con uno propio (o si hay uno cargado); con sello del proveedor puede quedar sin él.
ALTER TABLE fis_comprobante
  MODIFY certificado_id BINARY(16) NULL,
  MODIFY certificado_numero CHAR(20) COLLATE utf8mb4_bin NULL;
