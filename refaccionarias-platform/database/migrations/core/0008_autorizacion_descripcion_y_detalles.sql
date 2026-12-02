-- core/0008: lo que se autoriza, dicho en palabras (DEC-137, H1; IT-034).
-- descripcion: una frase para una persona, armada por quien pide la autorizacion y fija desde ese momento (no cambia si despues cambia el articulo).
-- detalles: arreglo JSON de { etiqueta, valor } con lo necesario para decidir. Nunca costo ni margen: lo arma el modulo que pide y se guarda tal cual.
-- motivo_requerido: la solicitud exige un motivo al aprobar o rechazar (core.autorizacion.motivo_requerido).
-- No cambia a que se liga una autorizacion ni su unicidad (core/0007). Las filas anteriores quedan sin descripcion.
ALTER TABLE core_autorizacion
  ADD COLUMN descripcion VARCHAR(300) NULL AFTER unidad,
  ADD COLUMN detalles JSON NULL AFTER descripcion,
  ADD COLUMN motivo_requerido TINYINT(1) NOT NULL DEFAULT 0 AFTER detalles,
  ADD CONSTRAINT ck_core_autorizacion_motivo_requerido CHECK (motivo_requerido IN (0, 1));
