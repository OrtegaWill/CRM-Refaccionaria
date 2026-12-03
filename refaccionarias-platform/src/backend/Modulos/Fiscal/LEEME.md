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
