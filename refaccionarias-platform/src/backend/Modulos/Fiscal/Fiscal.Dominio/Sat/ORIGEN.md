# Esquemas oficiales del SAT (recursos de produccion, IT-063)

Descargados el 2026-12-03, una sola vez y sin cambios, de `http://www.sat.gob.mx/` en la misma ruta que aquí (carpeta `sitio_internet/cfd/…`). Son los de SPEC-FIS-001 §6.1 punto 2 (S2): `cfdv40.xsd`, `tdCFDI.xsd`, `catCFDI.xsd` y `TimbreFiscalDigitalv11.xsd`. Van incrustados en el ensamblado y `ValidadorDeEsquema` los lee sin red; las pruebas usan estos mismos. Las hojas de transformación, solo de pruebas, están en `Pruebas/Unitarias/Fiscal/Sat`. Contenido público del SAT, sin datos personales.

Huellas SHA-256 (ruta relativa a esta carpeta):

```
2489b5b535f5cbc6a6c2db6132620de1833f85372512d01deea62880e700e276  ./sitio_internet/cfd/4/cfdv40.xsd
6c58936cb77576f839a4d7915953ceaf252b9eb9319f9458fe5bb67ae2bb0bb1  ./sitio_internet/cfd/catalogos/catCFDI.xsd
fb3d061fe9914500bef8beb3ea2e8722ee8a8224fa3af63643877a64c0ea05f7  ./sitio_internet/cfd/TimbreFiscalDigital/TimbreFiscalDigitalv11.xsd
b3b81fe4017b95d5477f23a32f47e8b0571683cfddfff1330508c75e02b504cd  ./sitio_internet/cfd/tipoDatos/tdCFDI/tdCFDI.xsd
```
