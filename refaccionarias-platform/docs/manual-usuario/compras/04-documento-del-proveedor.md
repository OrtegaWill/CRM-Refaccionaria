# Registrar el documento del proveedor

## Para qué sirve

Aquí se captura la factura o la nota de crédito del proveedor y se liga con lo que se recibió o devolvió. No registra pagos.

## Quién lo hace y qué permiso necesita

Lo hace quien tenga estos permisos:

- «Registrar, consultar y cancelar el documento del proveedor (factura y nota de crédito)».
- Quien administra documentos por pagar puede consultarlos. <!-- permiso: fin.cxp.administrar -->

## Antes de empezar

- La factura se liga con recepciones que aún no tengan documento; la nota de crédito, con devoluciones al proveedor.

## Pasos

1. Abra **Documentos del proveedor** (`/compras/documentos-proveedor`) y pulse **Registrar documento**.
2. Elija **Tipo de documento** (**Factura** o **Nota de crédito**) y el **Proveedor**.
3. Capture **Folio del proveedor**, **Fecha del documento (AAAA-MM-DD)** y, en la factura, **Vence (AAAA-MM-DD)**.
4. Capture **Subtotal** e **Impuestos (escriba 0 si no hay)**.
5. Marque las recepciones o devoluciones que cubre el documento y revise la **Diferencia contra el subtotal**.
6. Pulse **Registrar documento**. Si hay diferencia, se pide la autorización de otra persona.

   ![Lista de documentos del proveedor](imagenes/08-documentos-proveedor.png)

### Cancelar un documento

Abra el documento, pulse **Cancelar el documento**, elija el **Motivo** y confirme. Se libera lo recibido o devuelto para documentarlo de nuevo. Con pagos o aplicaciones no se puede cancelar.

## Si algo sale mal

- «Ya hay un documento vigente de este proveedor con ese tipo y ese folio.»
- «Una recepción o devolución ya tiene un documento vigente. Ábralo o cancélelo antes de capturar otro.» Use **Abrir el documento existente**.
- «Una recepción o devolución no corresponde: debe ser del mismo proveedor, de esta sucursal y del tipo que pide el documento.»
- «El documento ya tiene pagos o aplicaciones en cuentas por pagar: no se puede cancelar.»
- «El documento tiene adeudo y finanzas no está disponible: no se puede cancelar ahora.»

## Relacionado

- [Comprar directo y recibir](README.md)
- [Recibir en partes, corregir y devolver](03-recepcion-correccion-y-devolucion.md)
- [Referencia de pantallas](referencia.md)
