# Pantallas de FIS (IT-068, iteración P1 de SPEC-FIS-001, parte 1)

- **Sin conectar:** ni ruta, ni menú, ni bandera `fis` (parte 2). Punto de entrada: `ConfiguracionFiscal`. `FormularioDeReceptor` (panel; datos `{ terceroId, cliente }`; cierra con `true`) queda para el diálogo de Facturar (P2) y la ficha del tercero.
- **Cliente:** `@nucleo/fiscal` (`FiscalServicio`, tipos, `errorDeCampo`). Rutas `/api/v1/fis`: `preparacion`, `emisor`, `sucursal`, `emisor/certificados[/{id}/retirar]`, `catalogos[/{catalogo}]`, `claves-concepto[/faltantes]`, `unidades`, `impuestos`, `formas-pago`, `receptores/{terceroId}`.
- **Usa de otros módulos:** CAT (categorías, conceptos, unidades, impuestos) y POS (formas de pago de CORE). Sin permiso allá, se ve solo lo ya capturado en FIS.
- **Permisos:** `fis.emisor.administrar` (Emisor, Certificados), `fis.clave.administrar` (Claves, Unidades, Impuestos, Formas), `fis.factura.emitir` (receptor).
- **Trampas:** ningún valor fiscal en el código (todo sale de los catálogos cargados). La contraseña de la llave no entra en la huella de idempotencia: el intento se identifica con un contador de cambios. Un 409 de versión no se reenvía. Los días de alerta del certificado son el valor por omisión (60): el servidor no manda el parámetro.
