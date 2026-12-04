# IT-085 — Revisión, ciclo 1 (revisor, Opus, por lectura, 2026-12-03)

**PASA** por lectura, condicionado a la CI del PR 87. Menores: la copia firme no valida `DescuentoTipo` ni nulos en impuestos; sin prueba de cliente vacío, de producto sin existencias con precio convenido ni de convenido con precio en lista. El `listaPrecioId` vacío es centinela: TAL no debe usarlo como llave.
