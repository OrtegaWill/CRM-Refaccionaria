-- pos/0004: huella de la declaracion en cada intento del corte (DEC-157; SPEC-POS-001 5.1).
-- Tras una declaracion con diferencia, otra distinta en el mismo turno exige autorizacion aunque ya cuadre; para saber si es "otra distinta" el intento guarda la huella de lo declarado.
-- Los intentos anteriores quedan sin huella (NULL) y cuentan como distintos de cualquier declaracion. Sin llaves foraneas, como la tabla: se escribe en una conexion aparte mientras el turno esta bloqueado.
ALTER TABLE pos_corte_intento ADD COLUMN huella_declaracion BINARY(16) NULL AFTER valor_solicitado;
