# Estado del rediseño por capítulo

Interno: esta tabla no forma parte del manual. **Ningún capítulo captura pantallas mientras su fila no diga «sí»**; la redacción sí avanza. El coordinador la actualiza al fusionar IT-1035, IT-1075 e IT-1076 (IT-1072 ya está en `main`).

## Evidencia común

- Última corrida registrada de `rediseno` en `main`: 4364 de 4364 comprobaciones, con el paquete B (PR 693, commit `886639ccc`; `docs/CHECKPOINT.md`). Recorre a 1280×720 y 390×844 las secciones Caja, Ventas, Existencias, Compras, Catálogo, Crédito, Clientes, Seguimiento, Reportes, Administración y Taller. No recorre Inicio, Venta ni Fiscal.
- Guion manual: `docs/aceptacion/guion-prueba-a-fondo-rediseno.md` (IT-899). Los números § son sus apartados.

## Tabla

| Ficha | Capítulo | Rediseño verificado | Evidencia y pendiente |
|---|---|---|---|
| IT-1151 | Primeros pasos y pantalla común | pendiente de IT-1075 e IT-1076 | Guion §2 y §3; `rediseno` no cubre las pantallas de entrada (IT-1075) ni el tablero de Inicio (IT-1076) |
| IT-1152 | Venta de mostrador, en espera y documentos | pendiente de IT-1076 | Guion §4; recorrido `venta`; falta el panel de detalle de venta (IT-1076) |
| IT-1153 | Cotizaciones | sí | `rediseno` (Ventas) y guion §3 |
| IT-1154 | Caja: turno, cobro, movimientos y corte | sí | `rediseno` (Caja), guion §3 y §6 |
| IT-1155 | Cancelaciones y devoluciones | sí | `rediseno` (Ventas) y guion §3 |
| IT-1156 | Anticipos | pendiente de IT-1076 | Guion §3; falta el panel de detalle de anticipo (IT-1076). Además, DEC-330 punto 6 cambiará el orden de botones de «aplicar anticipo» después del instalador |
| IT-1157 | Facturación | no | Fiscal está fuera de `rediseno` (IT-1035, en espera por DEC-329 punto 5) y falta su tema oscuro (IT-1036); guion §8 |
| IT-1158 | Existencias, almacenes, mínimos y resurtido | sí | `rediseno` (Existencias) y guion §3 |
| IT-1159 | Conteos, ajustes, mermas y traspasos entre almacenes | sí | `rediseno` (Existencias) y guion §3 |
| IT-1160 | Compras, órdenes, recepciones y proveedores | sí | `rediseno` (Compras), guion §3 y §7 |
| IT-1161 | Catálogo de productos y precios | sí | `rediseno` (Catálogo) y guion §3 |
| IT-1162 | Búsqueda por vehículo y compatibilidad | sí | `rediseno` (Catálogo) y guion §3 |
| IT-1163 | Clientes, proveedores y unidades | sí | `rediseno` (Clientes) y guion §3 |
| IT-1164 | Crédito y cuentas por cobrar | sí | `rediseno` (Crédito) y guion §3 |
| IT-1165 | Cuentas por pagar | sí | `rediseno` (Crédito) y guion §3 |
| IT-1166 | Seguimiento comercial | sí | `rediseno` (Seguimiento), guion §3 y §5 |
| IT-1167 | Reportes y exportaciones | pendiente de IT-1076 | `rediseno` (Reportes) y guion §3; falta Exportaciones (IT-1076) |
| IT-1168 | Administración: usuarios, roles, PCs, autorizaciones, bitácora | sí | `rediseno` (Administración) y guion §3; PCs a 1280 px corregida y con recorrido `pcs` (IT-1072, PR 896, corrida 52224739575 en verde) |
| IT-1169 | Configuración de la sucursal | sí | `rediseno` (Administración) y guion §3 |
