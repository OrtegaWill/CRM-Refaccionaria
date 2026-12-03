# FIS (Fiscal México): armado del comprobante (IT-063, iteración B de SPEC-FIS-001)

Código puro en `Fiscal.Dominio` (sin base de datos, rutas ni registro en el anfitrión). Contrato: SPEC-FIS-001 §6.1 puntos 9 a 14.
- `Armado/`: `ArmadorDeIngreso`, `ArmadorDeEgreso`, `ArmadorDeGlobal`, `Cuadre` (punto 10, en millonésimas con enteros), `ValoresDeLaGlobal`.
- `Validacion/ValidadorDeComprobante`: independiente del armado (decimal, sin funciones compartidas). `Validar` = textos, cuentas y esquema; `ValidarCuentas` es la parte sin esquema que usan los armadores.
- `Validacion/ValidadorDeEsquema`: XML contra los `.xsd` de `Sat/` incrustados; conjunto compilado una vez (unos 0.2 s). Validar cuesta unos 2.5 ms un XML de 3 conceptos y 0.4 s uno de 500: las enumeraciones de `catCFDI.xsd` se recorren una a una.
- `Armado/TextosDelComprobante`: todo texto del comprobante se limpia y limita; las claves no se corrigen.
- `Xml/`: `ConstructorDeXml`, `CadenaOriginal` (escrita en código; igual a la hoja oficial del SAT, comprobado en pruebas), `Sellador` (SHA-256 con RSA; devuelve errores y no sella lo que no cumple el esquema).
- Todos los códigos del SAT y valores del contador entran como datos; el tope de ajuste (`fis.ajuste_centavos_maximo`) es parámetro.
- Pendiente: distinguir certificado de sello de e.firma (T10), a confirmar en la iteración de configuración.
- Pruebas: `Pruebas/Unitarias/Fiscal`. Los `.xsd` oficiales están en `Fiscal.Dominio/Sat` y las hojas `.xslt` en `Pruebas/Unitarias/Fiscal/Sat` (ver cada `ORIGEN.md`); nunca se descargan en ejecución.
- Trampas: `.gitattributes` de `Sat` evita convertir saltos de línea; las 32 combinaciones al azar (10,000 ventas, sus devoluciones y su global) llevan la carpeta a minuto y medio; el esquema se muestrea cada 500 ventas porque validar todas no cabe.

## Configuración (IT-064, iteración C): `Fiscal.Api`, `Fiscal.Aplicacion`, `Fiscal.Contratos`
Rutas `/api/v1/fis` (21, `no-store`): `GET|PUT /emisor`, `GET|PUT /sucursal`, `GET|POST /emisor/certificados` (multipart `cer`, `key`, `contrasena`, `esDeSello`), `POST .../{id}/retirar`, `GET /preparacion`, `GET /catalogos[/{catalogo}]`, `GET|PUT /claves-concepto` (+`/faltantes`), `/unidades`, `/impuestos`, `/formas-pago`, `GET|PUT /receptores/{terceroId}`.
- Tablas: `database/migrations/fis/0001` (solo configuración; sin llave a `cat_*`; llave a `ter_tercero` como excepción en `FronterasDeModulosPruebas`). Sin eventos (punto 7); bitácora sin secretos.
- Contratos usados: `ITerceros`, `IConceptos`, `ICategorias`, `IPermisos`, `IBitacora`, `IZonaDeLaSucursal`. Bloqueos: certificado bloquea la fila de `fis_emisor`; las correcciones bloquean su fila y comparan versión.
- Llave maestra: `Plataforma:Secretos:ArchivoDeLlave`. Linux: 32 bytes, modo 600. Windows: archivo `.dpapi` del instalador (DPAPI del equipo sobre los 32 bytes en Base64). AES-256-GCM, dato autenticado empresa, número y tipo.
- Catálogos: ZIP (`manifiesto.json` + un CSV por catálogo, formato en `CargadorDeCatalogos`); se carga con el comando `cargar-catalogos-fiscales <zip>` o al arrancar con `Plataforma:Fiscal:CatalogosZip` (los comandos no cargan por su cuenta).
- Herramienta `herramientas-ci/catalogos-sat <catCFDI.xls> <zip> [--publicado AAAA-MM-DD]` (ExcelDataReader, DEC-176). Trampas del archivo real: claves numéricas con formato de ceros, hoja de códigos postales partida y con renglón «Continúa en …», encabezados de dos renglones. `c_TasaOCuota` no trae clave: se numera `001`… en el orden del archivo (el contenido va en atributos); quien llegue a validar tasas compara por atributos, no por esa clave.
- El empaquetador lleva el ZIP con `--catalogos` y el instalador lo carga al instalar y actualizar. La huella del original decide «sin cambios»: si solo cambia la herramienta, el mismo `.xls` no se vuelve a cargar.
- Pendiente: ruta de credenciales [PAC]; `syn` por tipo de PC (iteración de pantallas).
- Sin confirmar con fuente: lugar del RFC en el certificado (2.5.4.45), número de serie como 20 dígitos ASCII, sello frente a e.firma (se pide declaración).

## Solicitud y cola (IT-072, iteración D): primera parte, puerto y simulador
- `Fiscal.Aplicacion/Proveedores/PuertoDelProveedor.cs`: `IProveedorTimbrado` (punto 8) y sus resultados como registros cerrados (`ResultadoDeTimbrado.Timbrado`, `YaTimbrado`, `Rechazado`, `NoEnviado`, `NoDisponible`, `NoSeSabe`, `CuentaDetenida`; búsqueda, cancelación, estado, descarga y prueba). `ReferenciaDeEnvio` = id en 32 hexadecimales en minúsculas. `SolicitudDeTimbrado.Crear` calcula el SHA-256. `AmbientesFiscales.EsElegible`: `PUT /emisor` solo acepta `pruebas` y `produccion` (candado 4).
- `ProveedorProtegido`: la cola llama siempre por aquí. Tiempo máximo 30 s; excepción, tiempo agotado, interrupción o respuesta nula = `NoSeSabe`, nunca `NoEnviado` (mutación 3).
- Candado 2: `VerificacionDeProveedores` (pura) y `Fiscal.Api/VerificadorDeProveedorAlArrancar` (registrado en `FiscalModulo`); lanza `ArranqueFiscalInvalidoException`, no la `ArranqueInvalidoException` del anfitrión (está en `Anfitrion.Sucursal`, fuera de la reserva). Sin adaptador, sí arranca.
- `Fiscal.Simulador/ProveedorSimulado` (clave `simulado`, `EsDeDesarrollo`): valida esquema y que venga sellado; agrega `tfd:TimbreFiscalDigital` con folio, certificado y RFC de proveedor ficticios; mismos bytes = `YaTimbrado`; `VecesTimbrado(referencia)` y `VecesCancelado(uuid)` para no duplicar; `Programar(referencia, GuionDeTimbrado…)` y `ProgramarCancelacion(uuid, GuionDeCancelacion…)`; `SinRed`, `CuentaSinTimbres`, `ConsultaPorReferencia`, `Demora`. Solo timbra con ambiente `simulado` (si no, `CuentaDetenida`).
- Pendiente de esta iteración: candado 1 (el proyecto no está en la solución ni referenciado: falta ampliar reserva a `Plataforma.sln`, csproj de pruebas y del anfitrión en Debug) y candado 3 (con `fis_comprobante`, migración `fis/0002`); el simulador aún no comprueba el sello contra la cadena original ni las reglas del punto 10.
