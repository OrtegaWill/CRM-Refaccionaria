# Glosario

Versión 0.1 — 2026-11-29. Términos tal como se usan en las fuentes y en este expediente. La columna "Ámbito" distingue lo que pertenece al núcleo de lo que es propio del giro.

| Término | Definición | Ámbito | Fuente |
|---|---|---|---|
| Plataforma | El producto principal: núcleo empresarial más módulos habilitables | Núcleo | D-15 §2 |
| Núcleo (CORE) | Capacidades compartidas que no conocen el giro de la empresa | Núcleo | D-15 §3.1 |
| Escenario vertical | Conjunto de módulos y extensiones que hacen operable un giro. El primero es refaccionaria con taller | Giro | D-15 §2 |
| Extensión de giro | Módulo que agrega datos y reglas de un sector a un módulo general (p. ej. compatibilidad vehicular sobre el catálogo) | Giro | D-15 §3.2 |
| Empresa | En las fuentes: "el cliente que compra el sistema" y a la vez la razón social que factura. Ambos sentidos están mezclados; ver DP-07 | Núcleo | D-02 §12.1 |
| Sucursal | Tienda u establecimiento de una empresa, con inventario, cajas y folios propios | Núcleo | D-01 §2, D-02 §12 |
| Bodega / Almacén | Lugar físico de existencias dentro de una sucursal. Las fuentes usan ambos términos como sinónimos | General | D-01 §7.5, D-02 §3.7 |
| Bodega central | Almacén que recibe las compras y surte a las sucursales por traspaso | General | D-05 §6 |
| Terminal / Dispositivo | Equipo autorizado (caja, mostrador, tableta) identificado con token propio | Núcleo | D-02 §13 |
| Caja | Punto de cobro con turnos y cortes | General | D-01 §8 |
| Punto de mostrador | Terminal de consulta y venta sin cobro. Solo se menciona, no está definido | General | D-01 §2 |
| Local-first | La operación esencial corre en la API y base de datos de la sucursal, sin depender de internet | Núcleo | D-01 §3 |
| Modo emergencia | Operación de las terminales contra el servidor central cuando falla el servidor local. No probado; ver C-05 | Núcleo | D-02 §13.5 |
| Outbox / Inbox | Patrón de sincronización: el evento se guarda en la misma transacción que la operación y se envía después con control de duplicados | Núcleo | D-01 §10.2 |
| Parte OEM | Número del fabricante del vehículo; identifica y cruza, no se vende | Giro (automotriz) | D-06 §1 |
| Parte comercial | Producto que se vende, con SKU interno | Giro / General | D-06 §1 |
| Aplicación / Compatibilidad | Relación confirmada entre una configuración de vehículo y una parte | Giro | D-06 §2 |
| Referencia cruzada | Equivalencia entre números de parte; bidireccional en búsqueda, la sustitución puede ser direccional | Giro | D-06 §5 |
| Apartado / Reserva | Compromiso sobre existencia que no es salida; tiene vigencia | General | D-05 §6 |
| Traspaso / Transferencia | Movimiento de mercancía entre bodegas o sucursales con estados | General | D-01 §7.6 |
| Kardex | Historial de movimientos de un producto | General | D-01 §7.5 |
| Toma física ciega | Conteo sin mostrar la existencia teórica | General | D-02 §3.7 |
| Folio | Consecutivo legible por sucursal y serie. Distinto del folio provisional offline y del identificador global | General | D-05 §1 |
| CFDI 4.0 | Comprobante fiscal digital mexicano | Localización México | D-07 |
| PAC | Proveedor autorizado de certificación que timbra el CFDI | Localización México | D-07 §3 |
| Factura global | CFDI que agrupa ventas al público en general de un periodo | Localización México | D-07 §6 |
| Orden de servicio (OS) | Documento que representa el trabajo a realizar a una unidad | Giro (taller) | D-02 §5.1, D-15 |
| Unidad | Lo que el taller recibe: "vehículo, maquinaria o equipo" | Giro (taller) | D-02 §5.1 |
| Bahía | Espacio físico de trabajo del taller | Giro (taller) | D-02 §5.1 |
| Mano de obra de catálogo / libre | Servicio con precio predefinido, o capturado al momento con descripción y precio | Giro (taller) | D-02 §5.1 |
| Documento comercial | Lo que se cobra al cliente (nota de venta o factura). Distinto de la OS y del consumo de inventario | General | D-15 |
| Flotilla | Cliente empresarial con varios vehículos, crédito y consumo por unidad | Giro | D-02 §4.7 |
| FRD | Documento "FRD Nexus Autoparts v1.0" que define M-01–M-18 y RN-01–RN-28. No está en el repositorio (X-01) | — | D-04 |
| Ola P0–P6 | Orden de desarrollo por dependencia en D-02 | — | D-02 §14 |
| Cliente de validación | Refaccionaria de vehículo pesado, cliente de la primera implementación; "Empresa 1" | — | D-13, D-02 §12.1 |
