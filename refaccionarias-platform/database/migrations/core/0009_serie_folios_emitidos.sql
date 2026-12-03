-- core/0009: folios emitidos por serie (DEC-143, IT-039).
-- folios_emitidos cuenta los folios que la serie ya entrego. Mientras sea 0 el prefijo y la longitud se pueden corregir; despues, no
-- (un folio impreso no se vuelve a escribir). Las series anteriores a esta migracion no llevaban la cuenta: se calcula a partir de
-- siguiente, de forma conservadora (una serie que arranco en un numero alto cuenta como usada).
-- No se agrega un indice unico por prefijo: las series viejas pueden repetirlo o tenerlo vacio, y actualizar una instalacion no puede fallar.
-- La unicidad del prefijo dentro de la empresa la exige la aplicacion al crear y al corregir.
ALTER TABLE core_serie_folio
  ADD COLUMN folios_emitidos BIGINT NOT NULL DEFAULT 0 AFTER longitud,
  ADD CONSTRAINT ck_core_serie_folio_folios_emitidos CHECK (folios_emitidos >= 0);
UPDATE core_serie_folio SET folios_emitidos = GREATEST(siguiente - 1, 0);
