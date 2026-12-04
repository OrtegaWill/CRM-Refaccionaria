# Pantallas de terceros (SPEC-TER-001)

- Lista, ficha por pestañas, alta y edición, contactos, direcciones, condiciones, historial, unidades y clasificaciones.
- La ficha ofrece además CRM (bandera `crm`) y «Datos fiscales» (IT-148: bandera `fis`, `fis.factura.emitir`, módulo admitido en la PC, rol cliente y no público en general), con el formulario de `app/fiscal`. TER no guarda ni lee datos fiscales del receptor.
- Unidades: otros módulos agregan secciones con `SECCIONES_DE_UNIDAD`, sin que TER los conozca.
