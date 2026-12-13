-- ven/0014: observaciones de la cancelacion y de la devolucion (SPEC-SYN-002 §13.2; diccionario de datos, ven_cancelacion y ven_devolucion; IT-551, DEC-265).
-- El cuerpo HTTP ya las recibia y solo iban a la bitacora; ahora se guardan, viajan en ven.documento.cancelado y ven.devolucion.registrada y la linea base
-- las exporta. Columna nula: las filas anteriores quedan sin observaciones. Texto libre del usuario (hasta 2000 caracteres, lo valida la operacion).
ALTER TABLE ven_cancelacion ADD COLUMN observaciones TEXT NULL AFTER saldo_favor_generado;
ALTER TABLE ven_devolucion ADD COLUMN observaciones TEXT NULL AFTER autorizacion_plazo_id;
