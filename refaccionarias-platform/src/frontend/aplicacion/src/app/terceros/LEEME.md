# Pantallas de terceros (SPEC-TER-001)

- Lista, ficha por pestañas, alta y edición, contactos, direcciones, condiciones, historial, unidades y clasificaciones.
- La ficha ofrece además CRM (bandera `crm`) y «Datos fiscales» (IT-148: bandera `fis`, `fis.factura.emitir`, módulo admitido en la PC, rol cliente y no público en general), con el formulario de `app/fiscal`. TER no guarda ni lee datos fiscales del receptor.
- Unidades: otros módulos agregan secciones con `SECCIONES_DE_UNIDAD`, sin que TER los conozca.
- Importación de clientes y proveedores (IT-203; §14): `importacion-terceros.ts`, abierta desde la lista con `ter.tercero.importar` (vista dentro de Terceros, sin ruta propia). Usa `POST/GET /ter/importaciones`, `/plantilla` y `/{id}`. Trampas: aplicar exige la `huella` de la simulación; sin respuesta, solo se repite el mismo envío (misma clave e `id`); `errores` y `advertencias` comparten `pagina`; la lista de cargas no los trae.
- Historial: la sección con `soloLectura` (módulo deshabilitado, D-12) se muestra y lo dice.
