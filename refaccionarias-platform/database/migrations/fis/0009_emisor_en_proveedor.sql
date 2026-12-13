-- SPEC-FIS-002 §5.2 (IT-592): id del emisor en el proveedor (merchantId de CFDI Express), por empresa, proveedor y ambiente, junto a su credencial.
-- No es secreto: se guarda en claro. Sin valor, el convertidor no arma la solicitud (fis.solicitud.falta_dato).
ALTER TABLE fis_credencial ADD COLUMN emisor_en_proveedor VARCHAR(64) NULL AFTER ambiente;
