# PAC: sandbox de CFDI Express (modo test)

Estado: la cuenta de pruebas existe y su llave `sk_test_` está guardada **fuera del repositorio**, en
`~/.secrets/cfdiexpress_sk_test` (permisos 600, carpeta 700). Verificada el 2026-12-06 con una consulta de solo
lectura (`GET /v1/invoices?limit=1` → 200, lista vacía). No se ha timbrado nada.

## En la Mac de desarrollo (2026-12-12)
La llave se lee de `~/.secrets/cfdiexpress_sk_test` y la configuración sin secretos está en
`~/.config/plataforma/cfdiexpress-test.env`. Verificada el 2026-12-12 con la consulta de solo lectura
(`GET /v1/invoices?limit=1` → 200, lista vacía). No se ha timbrado nada desde esta PC.

## Reglas
- La llave **nunca** va en el repositorio, en un commit, en un log, en un mensaje de error ni en una prueba.
  Solo se lee del archivo, en el momento de usarla, y no se imprime ni su inicio.
- Modo test únicamente: la llave debe empezar con `sk_test_`; el código rechaza cualquier otra (nunca `sk_live_`).
- El adaptador y las pruebas con el falso (FX1 a FX3) no usan la llave. La certificación contra el sandbox
  real (iteración posterior) sí, con tope de timbres de prueba fijado en su ficha.
- Ningún nombre del cliente ni de la cuenta va en el repositorio. Los CSD de prueba son los públicos del SAT.
- Timbrar o cancelar consume timbres del saldo de prueba: solo la iteración de certificación, y con Idempotency-Key.

## Configuración que leerá el adaptador (FX3)
| Clave | Valor en test |
|---|---|
| `CfdiExpress:Ambiente` | `test` |
| `CfdiExpress:UrlBase` | `https://api.cfdi.express` |
| `CfdiExpress:ArchivoDeLlave` | `~/.secrets/cfdiexpress_sk_test`, con la ruta completa en la configuración; nunca el valor |
| `Fiscal:Bandera` (`fis`) | apagada hasta decisión de Ortega |

Rotar la llave: crearla en el panel del proveedor, reemplazar el archivo (600), probar con la consulta de solo
lectura y revocar la anterior.
