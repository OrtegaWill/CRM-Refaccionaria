# Hallazgos 2026-12-05: permisos, bitácora y autorizaciones en las rutas del servidor de E1 (BR-CORE-003, BR-CORE-004)

Auditoría por lectura de `main` en `71b3ec7c`, sin compilar ni correr pruebas. Alcance: las 359 rutas mapeadas en
`Modulos/*/*.Api/*.cs`, contrastadas con la tabla de permisos de su especificación aprobada, y los casos de uso de las
acciones sensibles (cancelar, ajustar, autorizar, cambiar precio, reabrir, revertir, liberar, descartar). No repite
`docs/hallazgos/` (aislamiento, dinero, inventario, compras, sesiones) ni la bitácora entre sucursales (H-04 de la hoja
de decisiones).

## Resultado

**Sin defecto demostrable** contra BR-CORE-003 ni BR-CORE-004 en las rutas de E1.

## Revisado sin defecto demostrable

- **Rutas con solo sesión** (`ConSesion()` sin `ConPermiso`): todas comprueban el permiso dentro (caso de uso o manejador)
  y responden 403: cajas (`Caja.Aplicacion/Cajas.cs:34,79,149`), almacenes y ubicaciones (`Inventarios.Aplicacion/Almacenes.cs:87,135,246,333`),
  reglas de descuento (`Ventas.Api/RutasDeVentas.cs:225-228`, `cat.precio.administrar` en cada manejador), documentos y
  devoluciones de VEN (`RutasDeVentas.cs:116,140`; `RutasDeCorrecciones.cs:173,190`), cálculo de precios (`RutasDeVentas.cs:56`),
  compras, recepciones, devoluciones y costos (`Compras.Aplicacion/Compras.cs:86,138,164`; `CostosHistorial.cs:27`),
  traspasos, ajustes y valuación de INV (`Traspasos.cs:65`; `Ajustes.cs:57,78`; `Consultas.cs:290`), consultas de FIN
  (`Finanzas.Aplicacion/Consultas.cs:67-72,213,234`) y `/fis/preparacion` (`RutasDeFiscal.cs:347`, «cualquiera de FIS»).
- **Permiso por ruta contra la especificación:** FIS (SPEC-FIS-001 §5, tabla de rutas), AUT (SPEC-AUT-001 §5), POS
  (SPEC-POS-001 §5), COM (SPEC-COM-001 §5, cancelar con `com.compra.registrar`), INV conteos (SPEC-INV-002 §5, cancelar con
  `inv.conteo.ejecutar`) coinciden.
- **Bitácora de acciones sensibles** con valor anterior y nuevo: cancelar venta (`CancelarVenta.cs:215`), cancelar o
  cerrar compra (`Compras.cs:752`), cancelar y descartar comprobante (`CancelarComprobante.cs:145`, `DescartarComprobante.cs:60`),
  reabrir turno (`Cortes.cs:536`), liberar reserva (`LiberacionManual.cs:58`), activar y descartar versión de AUT
  (`Versiones.cs:244,296`), cajas y almacenes (alta y cambio).
- **Autorización registrada y no reutilizable:** los 18 consumidores de `IAutorizaciones.ExigirAsync` atan la solicitud a
  una huella del documento y del valor exacto (p. ej. `Recepciones.cs:197-201`, `Libro.cs:422`, `MovimientoManual.cs:114`,
  `Anticipos.cs:420-427`, `CancelarComprobante.cs:234`); CORE la consume una vez con `UPDATE … WHERE estado='aprobada'`
  (`Core.Aplicacion/Transversales/Autorizaciones.cs` `ConsumirAsync`) y la adjunta a la bitácora. Los reintentos sin
  identificador (`MovimientoManual.cs:125`, `CorreccionesComun.cs:111`) solo encuentran una aprobada de la misma persona,
  acción, documento, valor y unidad.

## Observaciones para decisión (no son defecto de código; no se corrigen aquí)

1. **Documentos contradictorios en lectura de almacenes.** `EXP/08-specifications/inventarios/SPEC-INV-001` §6 (tabla
   de API) pide `core.sucursal.administrar` para `GET /inv/almacenes` y `/inv/ubicaciones`; `EXP/04-architecture/catalogo-api.md:158,690-691`
   y el código (`Inventarios.Api/RutasDeAlmacenes.cs:25-31`) usan `inv.existencia.consultar`. Sugerencia: alinear la tabla
   de la especificación con el catálogo (duda T3 de la misma especificación).
2. **Alcance propio en `GET /ven/documentos`.** SPEC-VEN-001 §6.1 dice «con `rep.ventas.consultar` de alcance propio
   solo se listan los del usuario», pero `permisos.md` modela lo propio como otro código (`rep.ventas.consultar_propias`)
   y VEN no lo reconoce (`RutasDeVentas.cs:115-118`): quien solo tenga ese permiso recibe 403. Si ese rol también tiene
   `ven.venta.crear`, el efecto es el esperado. Decide el coordinador si la redacción de la especificación se corrige.

Limpieza: sin procesos ni contenedores propios (solo lectura).
