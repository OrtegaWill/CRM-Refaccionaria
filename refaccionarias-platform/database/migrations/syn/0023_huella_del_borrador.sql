-- syn/0023: huella del borrador de cada version publicada (enmienda de la politica de precios E3 y E5, DEC-282 y DEC-284; SPEC-SYN-002 §8.5; IT-701).
-- huella_borrador: SHA-256 de ambito y del resumen de cada bloque exportado (la misma huella que muestra el GET de diferencias). Publicar desde el portal
-- la compara con la de la ULTIMA publicada del ambito: igual, devuelve esa version sin crear numero. Restaurar guarda la de los bloques restaurados.
-- Nula en las versiones publicadas antes de esta migracion. Solo la usa el central.

ALTER TABLE syn_version_publicada
  ADD COLUMN huella_borrador BINARY(32) NULL;
