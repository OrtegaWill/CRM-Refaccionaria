# Avisos de terceros

Material de terceros que viaja dentro del servidor, con su licencia.

## SecLists — lista de contraseñas comunes

Las entradas en inglés de `Modulos/Core/Core.Dominio/contrasenas-comunes.txt` (unas 890) se tomaron, en su orden y solo las de 4 a 8 caracteres, de
`Passwords/Common-Credentials/10k-most-common.txt` de SecLists, de Daniel Miessler (https://github.com/danielmiessler/SecLists), publicado bajo la licencia MIT.
Las primeras entradas (en español y términos del negocio) son una lista propia del proyecto y no llevan material de terceros.

```text
MIT License

Copyright (c) 2018 Daniel Miessler

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Exportación de reportes (IT-056 parte 4): PDFsharp, MigraDoc y Open XML SDK

El servidor genera los PDF con **PDFsharp y MigraDoc** (paquete `PDFsharp-MigraDoc`, empira Software GmbH, https://www.pdfsharp.net) y las hojas de cálculo con el **Open XML SDK**
(paquete `DocumentFormat.OpenXml`, Microsoft, https://github.com/dotnet/Open-XML-SDK). Los tres se publican bajo la licencia MIT; no llevan componentes del sistema ni dependencias GPL.
Se usan como paquetes NuGet sin modificarlos: el aviso de derechos y el texto de la licencia viajan en cada paquete (carpeta del paquete, archivo `LICENSE`).

```text
MIT License

Copyright (c) empira Software GmbH (PDFsharp y MigraDoc) y Microsoft Corporation (Open XML SDK)

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Liberation Sans: tipografía del PDF

Los PDF (cotizaciones de ventas y reportes) incrustan la familia **Liberation Sans**, regular y negrita (`Compartido/Pdf/Fuentes/LiberationSans-Regular.ttf` y `LiberationSans-Bold.ttf`), para que el documento
salga igual en Windows y en Linux sin pedirle fuentes al sistema. Copyright (c) 2010 Google Corporation con los nombres reservados Arimo, Tinos y Cousine; copyright (c) 2012 Red Hat, Inc. con el nombre
reservado Liberation. Se publica bajo la licencia **SIL Open Font License 1.1** (OFL), cuyo texto completo está en `Compartido/Pdf/Fuentes/OFL-LiberationSans.txt` y viaja junto a las fuentes. Las fuentes
no se modifican ni se venden por separado.

## Esquemas y hojas de transformación del SAT (IT-063)

Archivos públicos del Servicio de Administración Tributaria, copiados sin cambios de `http://www.sat.gob.mx/sitio_internet/cfd/…` el 2026-12-03, con sus huellas SHA-256 en el `ORIGEN.md` de cada carpeta. No se atribuye aquí ninguna licencia: no se leyó una en la descarga.

- `Modulos/Fiscal/Fiscal.Dominio/Sat`: `cfdv40.xsd`, `tdCFDI.xsd`, `catCFDI.xsd` (unos 6 MB) y `TimbreFiscalDigitalv11.xsd`, incrustados en el ensamblado de producción para validar el XML sin red.
- `Pruebas/Unitarias/Fiscal/Sat`: `cadenaoriginal_4_0.xslt` y las hojas que incluye, solo para pruebas; no se distribuyen con el producto.
- `instalador/catalogos/catalogos-sat.zip` (IT-454, DEC-252): los 17 catálogos del anexo 20 (`catCFDI_V_4_20261204.xls`, publicado el 2026-12-04) convertidos a CSV por `herramientas-ci/catalogos-sat`, con las huellas del original y del ZIP en su `ORIGEN.md`. Se distribuyen con cada instalador y se cargan en la base al instalar. Datos públicos del SAT; no se atribuye aquí ninguna licencia.

## Protección de la llave en Windows (IT-064): System.Security.Cryptography.ProtectedData

El servidor abre en Windows la llave protegida con DPAPI mediante el paquete NuGet `System.Security.Cryptography.ProtectedData` 10.0.15 (Microsoft, https://github.com/dotnet/dotnet), publicado bajo la licencia MIT.
Se usa como paquete sin modificarlo: el aviso de derechos viaja en el paquete.

```text
MIT License

Copyright (c) Microsoft Corporation

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Conversión de los catálogos del SAT (IT-064, DEC-176): ExcelDataReader

La herramienta `herramientas-ci/catalogos-sat` lee como datos el catálogo `.xls` oficial del SAT con el paquete NuGet `ExcelDataReader` 3.9.0 (ExcelDataReader developers, https://github.com/ExcelDataReader/ExcelDataReader),
publicado bajo la licencia MIT (expresión de licencia del paquete). Corre fuera del servidor y no viaja en sus paquetes. El `.xls` del SAT no se versiona.

```text
MIT License

Copyright (c) ExcelDataReader developers

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```
