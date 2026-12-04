# Pantallas de FIS (IT-068, IT-073 e IT-091; SPEC-FIS-001, P1 y P2)

Todo detrás de la bandera `fis`, apagada.

- **Rutas:** `/administracion/fiscal` (`rutas.ts`, hija de Administración; su entrada de menú está en `administracion/administracion.ts`) y `/ventas/facturas` (en `ventas/rutas.ts`; pide además `venPos`).
- **P2:** `facturar-dialogo.ts` (facturar una venta), `facturas.ts` (lista y detalle), `comprobante-panel.ts` y `comprobante-vista.ts` (detalle y XML), `estado-fiscal.ts` (insignia y botón en el detalle de la venta y en el cobro), `comprobante-comun.ts` (estados e intervalos de relectura).
- **Cliente:** `@nucleo/fiscal` (`FiscalServicio`, tipos, `errorDeCampo`), solo desde código diferido. Rutas `/api/v1/fis`: `preparacion`, `emisor`, `sucursal`, `emisor/certificados[/{id}/retirar]`, `catalogos[/{catalogo}]`, `claves-concepto[/faltantes]`, `unidades`, `impuestos`, `formas-pago`, `receptores/{terceroId}`, `comprobantes[/{id}[/xml]]`, `documentos/{documentoId}`.
- **Usa de otros módulos:** CAT (categorías, conceptos, unidades, impuestos), POS (formas de pago de CORE) y VEN (la venta que se factura). Sin permiso allá, se ve solo lo ya capturado en FIS.
- **Permisos:** `fis.emisor.administrar` (Emisor, Certificados), `fis.clave.administrar` (Claves, Unidades, Impuestos, Formas), `fis.factura.emitir` (receptor y facturar), `fis.comprobante.consultar` (lista, detalle, XML y estado en la venta).
- **PC:** `syn/0008` abre `fis` en Mostrador y Caja; Administración ya admite todo.
- **Pendiente:** sin vista previa (falta `/comprobantes/revisar` en el servidor); el PDF lo descarga «Ver factura» desde `GET /comprobantes/{id}/pdf` (IT-099, botón `data-pdf`); descartar, sustituir, cancelar y verificar son de P3. `FormularioDeReceptor` falta en la ficha del tercero.
- **Trampas:** ningún valor fiscal en el código (todo sale de los catálogos cargados). La contraseña de la llave no entra en la huella de idempotencia. Con la respuesta perdida el envío queda congelado (misma clave y cuerpo). Un 409 de versión no se reenvía. Los avisos de vigencia son 60, 30, 15 y 7 días (`vigencia.ts`); el 60 es el valor por omisión del parámetro porque el servidor no lo manda. `--include` de `ng test` es relativo a `aplicacion/src` (`app/fiscal/**`).
