# Herramienta de la fase 0: autorización por equipo físico

Qué es: lo necesario para hacer la **fase 0** de
`docs/propuestas/propuesta-unica-autorizacion-por-equipo-fisico-2026-12-23.md` (DEC-314; Mac incluida por
DEC-316) en equipos reales. No es parte del producto, ni de `Plataforma.sln`, ni de la CI. No usa base de
datos ni datos reales. Todos los certificados y llaves **se crean al ejecutar**, en cada máquina; el
repositorio no lleva ninguno (`.gitignore` de esta carpeta).

| Archivo | Para qué |
|---|---|
| `GUIA.md` | Paso a paso de las 11 pruebas, la prueba extra y las de Mac |
| `RESULTADOS.md` | Tabla para anotar (real o virtual; lo virtual es orientativo) |
| `servidor/` | Servidor de prueba .NET 10 (Kestrel) y `servidor-admin.sh` |
| `windows/` | Guiones PowerShell: `estado`, `preparar`, `crear-certificado-equipo`, `limpiar`, `servidor-admin` |
| `mac/preparar-equipo.sh` | Mac: estado, crear (Secure Enclave o software), confianza, preferencia, política de Chrome, limpiar |

## Compilar y arrancar

```
cd servidor
dotnet build
dotnet run -c Release -- --modo autoridad          # modo B: autoridad local 9999 con límite de nombres
dotnet run -c Release -- --modo autofirmado        # modo A: servidor autofirmado 9999
dotnet run -c Release -- renovar --modo autoridad  # nuevo certificado del servidor; el que corre lo toma solo
dotnet run -c Release -- borrar-datos
```

Puertos: 8443 (HTTPS, pide certificado de cliente sin exigirlo) y 8080 (HTTP: solo `/confianza`, con el
certificado público, y `/api/admin/*`, que solo responde a 127.0.0.1). Opciones: `--puerto`,
`--puerto-http`, `--nombres`, `--dias`, `--solo-local`, `--datos`.

Qué hace el servidor: `ClientCertificateMode.AllowCertificate`, acepta cualquier certificado en TLS, toma
la huella SHA-256 de `Connection.ClientCertificate` (nunca de un encabezado), revisa la lista de revocadas
**en cada petición** (`revocadas.txt` en la carpeta de datos, o `/revocar-esta` y `/api/admin/revocar`),
elige el certificado del servidor en cada conexión (`ServerCertificateSelector`) y recarga el archivo
cuando cambia; si el nuevo no abre, sigue con el anterior y lo registra. El `.p12` de teléfono (RSA 2048,
3DES, contraseña aleatoria de 16) vive solo en memoria, se descarga una vez y vence a los 5 minutos.

## Qué comprobó el agente (Mac, macOS 27, .NET 10.0.404, 23-dic-2026)

- `dotnet build` sin avisos. Servidor en loopback, con `curl` y `openssl`: la huella mostrada es igual a la
  de `openssl x509 -fingerprint -sha256`; sin certificado dice "sin certificado"; un encabezado con huella
  se ignora; al revocar, la petición siguiente **en la misma conexión** recibe 403; `renovar` cambió la
  serie del certificado del servidor sin reiniciar (mismo PID); un archivo dañado no lo tumba; openssl
  valida el certificado del servidor contra la autoridad 9999 con su límite de nombres; el `.p12` usa
  3DES/SHA-1 y la segunda descarga da 410. En la Mac el servidor solo negoció TLS 1.2 (limitación de macOS,
  no del código); en Windows y Linux se espera también 1.3.
- Guiones PowerShell: **no se ejecutaron** (no hay Windows). Solo se revisó su sintaxis con el analizador
  de PowerShell 7.5 (`System.Management.Automation.Language.Parser`): 0 errores. PSScriptAnalyzer no estaba
  disponible. Llevan BOM UTF-8 para Windows PowerShell 5.1.
- `mac/preparar-equipo.sh`: pasa `shellcheck` y se ejecutó en la Mac con limpieza completa: `crear --se`
  (Secure Enclave, `sc_auth`, vigencia cambiada a 9999 sobre la misma llave; exportar falla: correcto),
  `crear --software` en un llavero temporal, `politica-chrome` y `quitar-politica-chrome` sobre un dominio
  de preferencias falso (conserva la entrada ajena), `confianza` hasta la confirmación (sin `sudo`),
  `estado` y `limpiar`. No se tocó el llavero de sesión, Chrome ni la confianza del sistema.

## Qué NO se probó

Ningún navegador, teléfono, TPM ni Windows; el servidor en Windows y Linux; la política
`AutoSelectCertificateForUrls` real; `security set-identity-preference` (falló con código 36 en el llavero
temporal: puede deberse al llavero de prueba; la guía da el camino a mano); `sudo security add-trusted-cert`.

## Decisiones tomadas por ambigüedad (lo más seguro)

- Los guiones de Windows están separados en `preparar.ps1` (administrador: confianza y políticas) y
  `crear-certificado-equipo.ps1` (cuenta de siempre, sin administrador), como dice la propuesta.
  `crear-certificado-equipo.ps1` se relanza con Windows PowerShell 5.1 si se abre en PowerShell 7, porque
  `New-SelfSignedCertificate` es del módulo PKI de 5.1.
- El certificado de la PC es ECDSA P-256 (como la propuesta); el de teléfonos RSA 2048; el de la Mac con
  Secure Enclave es P-256 y el de Mac por software es RSA 2048 porque el importador de macOS falló con EC.
- En la Mac, `--software` **no** cumple "no exportable" (se comprobó que la llave se exporta pese a `-x`).
  Solo `--se` lo cumple. La identidad de Secure Enclave la firma un emisor temporal cuya llave se borra al
  firmar (la llave del Secure Enclave no puede autofirmarse desde la terminal); el servidor solo mira la huella.
- La administración del servidor (`/api/admin/*`) solo responde a 127.0.0.1. `/revocar-esta` revoca solo el
  certificado de la propia conexión.
- La autoridad del modo B limita los nombres a `localhost`, el nombre del equipo, `nombre.local`, los
  `--nombres` dados y las redes IPv4 privadas (10/8, 172.16/12, 192.168/16, 127/8).
- Las llaves de prueba del servidor se guardan sin contraseña en la carpeta de datos del usuario (fuera
  del repositorio); `borrar-datos` las elimina.
