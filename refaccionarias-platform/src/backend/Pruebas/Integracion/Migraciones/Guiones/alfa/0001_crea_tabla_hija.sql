CREATE TABLE alfa_prueba_hija (
  id BINARY(16) NOT NULL,
  base_id BINARY(16) NOT NULL,
  PRIMARY KEY (id),
  CONSTRAINT fk_alfa_prueba_hija_base FOREIGN KEY (base_id) REFERENCES core_prueba_base (id)
) ENGINE=InnoDB;
