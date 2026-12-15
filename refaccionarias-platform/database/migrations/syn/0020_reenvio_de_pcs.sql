-- syn/0020: reenvio unico de las PCs al central (IT-647; SPEC-SYN-002 §8.6; ADR-016).
-- Sucursal: pcs_reenviadas_en marca que el enlace ya publico una vez syn.pc.actualizada por cada PC no pendiente (las sucursales enlazadas
-- antes de IT-609 no las habian mandado). Nula: aun no. Se escribe en la misma transaccion que los eventos.

ALTER TABLE syn_enlace
  ADD COLUMN pcs_reenviadas_en DATETIME(3) NULL;
