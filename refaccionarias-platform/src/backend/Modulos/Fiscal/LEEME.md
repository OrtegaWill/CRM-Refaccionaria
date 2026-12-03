# FIS (Fiscal México): armado del comprobante (IT-063, iteración B de SPEC-FIS-001)

Código puro en `Fiscal.Dominio` (sin base de datos, rutas ni registro en el anfitrión). Contrato: SPEC-FIS-001 §6.1 puntos 9 a 14.
- `Armado/`: `ArmadorDeIngreso`, `ArmadorDeEgreso`, `ArmadorDeGlobal`, `Cuadre` (punto 10, en millonésimas con enteros), `ValoresDeLaGlobal`.
- `Validacion/ValidadorDeComprobante`: independiente del armado (decimal, sin funciones compartidas).
- `Xml/`: `ConstructorDeXml`, `CadenaOriginal` (escrita en código; igual a la hoja oficial del SAT, comprobado en pruebas), `Sellador` (SHA-256 con RSA).
- Todos los códigos del SAT y valores del contador entran como datos; el tope de ajuste (`fis.ajuste_centavos_maximo`) es parámetro.
- Pendiente: distinguir certificado de sello de e.firma (T10), a confirmar en la iteración de configuración.
- Pruebas: `Pruebas/Unitarias/Fiscal`. Los archivos oficiales del SAT están en `Fiscal/Sat` (ver `ORIGEN.md`); nunca se descargan en ejecución.
- Trampas: `.gitattributes` de `Sat` evita convertir saltos de línea; las 32 combinaciones al azar tardan unos 35 s.
