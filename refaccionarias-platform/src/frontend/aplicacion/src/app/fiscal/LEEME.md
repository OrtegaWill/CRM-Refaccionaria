# Pantallas de FIS (IT-068 e IT-073, iteración P1 de SPEC-FIS-001)

- **Conexión (IT-073):** ruta `/administracion/fiscal` (`rutas.ts`, hija de Administración) detrás de la bandera `fis`, apagada. La entrada «Configuración fiscal» del menú de subsecciones está en `administracion/administracion.ts`, con la misma bandera y los mismos permisos. `FormularioDeReceptor` (panel; datos `{ terceroId, cliente }`; cierra con `true`) queda para el diálogo de Facturar (P2) y la ficha del tercero.
- **Cliente:** `@nucleo/fiscal` (`FiscalServicio`, tipos, `errorDeCampo`), solo desde código diferido. Rutas `/api/v1/fis`: `preparacion`, `emisor`, `sucursal`, `emisor/certificados[/{id}/retirar]`, `catalogos[/{catalogo}]`, `claves-concepto[/faltantes]`, `unidades`, `impuestos`, `formas-pago`, `receptores/{terceroId}`.
- **Usa de otros módulos:** CAT (categorías, conceptos, unidades, impuestos) y POS (formas de pago de CORE). Sin permiso allá, se ve solo lo ya capturado en FIS.
- **Permisos:** `fis.emisor.administrar` (Emisor, Certificados), `fis.clave.administrar` (Claves, Unidades, Impuestos, Formas), `fis.factura.emitir` (receptor).
- **PC:** `syn/0008` abre `fis` en Mostrador y Caja; Administración ya admite todo.
- **Trampas:** ningún valor fiscal en el código (todo sale de los catálogos cargados). La contraseña de la llave no entra en la huella de idempotencia: el intento se identifica con un contador de cambios. Un 409 de versión no se reenvía. Los avisos de vigencia son 60, 30, 15 y 7 días (`vigencia.ts`); el 60 es el valor por omisión del parámetro porque el servidor no lo manda.
