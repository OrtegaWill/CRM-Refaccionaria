# Guion de aceptación de la fase 1: autorización por equipo físico

- **Para:** Ortega, después de instalar la rama `integra/autorizacion-fase1`. **Ficha:** IT-894. **Fecha:** 2026-12-25.
- **Datos:** todos ficticios. `<servidor>:<puerto>`, `<código>` (8 dígitos) y `<huella>` son los que muestra el instalador o la pantalla; no se escriben en el repositorio.
- **Marcas:** [ADMIN] PowerShell como administrador; [USUARIO] la cuenta de siempre, sin elevar; [TPM]; [DOMINIO]; [EDGE/CHROME] navegador con ventana; [PENDIENTE DE FUSIÓN] el PR de la pantalla o guion aún no está fusionado, el paso no se puede hacer hasta entonces.
- **Anotar en cada paso:** fecha, versión de Windows, salida completa y PASA o FALLA. Un paso solo pasa si coincide con el resultado esperado.
- Carpeta `W` = `refaccionarias-platform\instalador\windows` del paquete. Cada paso cita el PR o la ficha para que un fallo se remita a quien lo implementó.
- Antes de empezar, corregir lo que dejó abierto IT-880 parte A: H1 y H2 del PR 711 (arreglo por posición y ruta relativa en `-Autoridad`). Sin eso, los pasos 3 y 4 salen con código 7.

## 0. Preparación
| # | Acción | Esperado | Remite a |
|---|---|---|---|
| 0.1 | [ADMIN] `W\confiar-pc.ps1 -Archivo <ruta absoluta>\autoridad-local.crt -Huella "<huella>"` | «Listo: esta PC confía…»; la autoridad aparece en `Cert:\LocalMachine\Root`. Con huella equivocada: error y nada instalado. | PR 711 (IT-849) [PENDIENTE DE FUSIÓN] |
| 0.2 | [ADMIN] `W\autorizar-equipo.ps1 -Preparar -Direccion https://<servidor>:<puerto>`; repetir | «2 entrada(s) agregada(s)»; repetir da «0 entrada(s)». Claves `AutoSelectCertificateForUrls` de Edge y Chrome en `HKLM\SOFTWARE\Policies`. | PR 711 [PENDIENTE DE FUSIÓN] |
| 0.3 | [DOMINIO] `gpupdate /force`, cerrar sesión y volver; revisar si las claves siguen | Siguen. Si la política de dominio las pisa, anotar la política (no hay arreglo en esta fase). PASA si las claves siguen tras `gpupdate`; FALLA si la política de dominio las quita (anotar la política). | IT-880 B6 |
| 0.4 | [DOMINIO] `Get-ExecutionPolicy -List`; correr los guiones con `-ExecutionPolicy Bypass` | Corren. Si la política de dominio lo impide, anotar cuál. PASA si los guiones corren con `-ExecutionPolicy Bypass`; FALLA si la política de dominio lo impide (anotar cuál). | IT-880 B6 |

## 1. Autorizar una PC (guion de Windows)
| # | Acción | Esperado | Remite a |
|---|---|---|---|
| 1.1 | En la administración de PCs de otra PC ya autorizada, dar de alta la PC nueva y generar el código | La PC nueva aparece `pendiente`; el código vigente muestra su vencimiento (15 minutos). Pantalla: ver 7. | IT-845 (PR 730), IT-851 (PR 717) [PENDIENTE DE FUSIÓN] |
| 1.2 | [USUARIO, no admin] `W\autorizar-equipo.ps1 -Direccion https://<servidor>:<puerto> -Codigo <código> -Autoridad <ruta absoluta>\autoridad-local.crt -Huella "<huella>"` | Aparece UAC; al aprobarlo, «Equipo autorizado (protección: tpm\|software)», código de salida 0. Anotar la protección. | PR 711 (IT-849), IT-880 B3 [PENDIENTE DE FUSIÓN] |
| 1.3 | Repetir cancelando el UAC | Salida 3; sin cambios; el código sigue vigente. | IT-880 B3.2 |
| 1.4 | Repetir con credencial de otra cuenta de soporte en el UAC | El guion lo rechaza o lo detecta; el certificado debe quedar en la cuenta de siempre. Anotar qué pasa. PASA si el guion rechaza o detecta la cuenta ajena y el certificado queda en la cuenta de siempre; FALLA si queda en otra cuenta (anotar qué pasa). | IT-880 B3.3 |
| 1.5 | `Get-ChildItem Cert:\CurrentUser\My \| ? FriendlyName -like 'plataforma-equipo*' \| fl Subject,Thumbprint,FriendlyName` | Uno solo, `O=Plataforma-Equipos`. | IT-880 B3.4 |
| 1.6 | La PC pasa a `activa` en la administración; la lista muestra método «equipo» y la protección | PASA si coincide. La respuesta de la API no trae la huella ni el código. | IT-844 (PR 721), IT-845 [PENDIENTE DE FUSIÓN] |

## 2. Activar con el certificado y entrar
| # | Acción | Esperado | Remite a |
|---|---|---|---|
| 2.1 | [EDGE/CHROME] Cerrar todas las ventanas y abrir `https://<servidor>:<puerto>` | Entra sin diálogo de selección de certificado y sin advertencia de TLS. | IT-843 (PR 709), IT-880 B5.1 [PENDIENTE DE FUSIÓN] |
| 2.2 | `edge://policy` y `chrome://policy` | `AutoSelectCertificateForUrls` con estado «OK»; anotar el valor. | IT-880 B5.2 |
| 2.3 | Otra identidad en `Cert:\CurrentUser\My` de otra dirección | No se presenta en la primera dirección. | IT-880 B5.3 |
| 2.4 | Abrir sesión con un usuario | Sesión abierta; la PC propia se reconoce (no se puede revocar a sí misma, DEC-091). | IT-843 [PENDIENTE DE FUSIÓN], IT-850 (PR 715, ya fusionado) |
| 2.5 | Con el mismo código, intentar activar otra PC | 422 uniforme `syn.activacion.no_valida` (un solo uso). | IT-844 [PENDIENTE DE FUSIÓN] |

## 3. Rechazo de una PC sin autorización o revocada
| # | Acción | Esperado | Remite a |
|---|---|---|---|
| 3.1 | En una PC sin certificado de este servidor, abrir la dirección | 403; no entra. | IT-842 (PR 704, fusionado) |
| 3.2 | Con un certificado no registrado de otro equipo | 403 con motivo `no-reconocida`. | IT-842 |
| 3.3 | Tras el paso 5 (revocar), abrir la dirección con el certificado de la PC revocada | 403 con motivo `revocada`; la sesión de esa PC ya está cerrada. | IT-846 (PR 737) [PENDIENTE DE FUSIÓN] |

## 4. Renovación del certificado del servidor
| # | Acción | Esperado | Remite a |
|---|---|---|---|
| 4.1 | [ADMIN] `schtasks /Query /TN <tarea de renovación> /V /FO LIST` | Cuenta SYSTEM, diaria. | PR 699 (IT-848) [PENDIENTE DE FUSIÓN], IT-880 B1.1 |
| 4.2 | [ADMIN] `powershell -File W\renovar-certificado.ps1` | «quedan N días (umbral 60); no se cambió nada», código 0. Anotar `registro\renovar-certificado.log`. | PR 699 [PENDIENTE DE FUSIÓN] |
| 4.3 | [ADMIN] Cambiar `pki\servidor.crt` por uno de menos de 60 días; repetir 4.2 | «renovado; vigente hasta…»; archivos `servidor.pfx/.crt/.san` nuevos; sin temporales `.*.nuevo`. | PR 699 [PENDIENTE DE FUSIÓN] |
| 4.4 | Con el servicio web en marcha, comparar la huella del certificado antes y después de 4.3 (candado del navegador u `openssl s_client`) | Se sirve el nuevo sin reiniciar el servicio. | IT-847 (PR 720), IT-880 B1.5 [PENDIENTE DE FUSIÓN] |
| 4.5 | `schtasks /Run /TN <tarea>`; revisar el `.log` | Línea de la tarea, cuenta SYSTEM. El archivo DPAPI copiado a otro equipo no abre. | IT-880 B1.6 |
| 4.6 | `icacls W\..\pki` y `icacls W\..\secretos` | `pki`: LocalService solo (RX); `secretos`: solo SYSTEM y Administradores. | IT-880 B1.4 |
| 4.7 | Con una PC ya autorizada, entrar de nuevo tras 4.3 | Entra igual: el certificado de la PC no depende del del servidor. | IT-848/847 |

## 5. Autorizar de nuevo, editar y anular código
| # | Acción | Esperado | Remite a |
|---|---|---|---|
| 5.1 | Generar código sobre una PC `activa` | Se genera sin pedir lugar en la licencia. Mientras no se use, la PC sigue entrando. | IT-845 (PR 730) [PENDIENTE DE FUSIÓN] |
| 5.2 | Usar el código en esa PC con otro certificado (repetir 1.2) | Misma PC (mismo nombre, tipo y caja), `activa`; el certificado anterior da 403 `no-reconocida`; el nuevo entra. Bitácora: `autorizar_de_nuevo` con la huella anterior. | IT-845, CA-314-08 [PENDIENTE DE FUSIÓN] |
| 5.3 | Generar código sobre una PC `suspendida` | 409 `syn.dispositivo.transicion_invalida`. | IT-845 [PENDIENTE DE FUSIÓN] |
| 5.4 | Editar nombre y tipo de una PC `activa` | Se guardan; estado y autorización no cambian. Sobre una `revocada`: 409. Con versión vieja: 409 de concurrencia. | IT-845 (`PATCH`) [PENDIENTE DE FUSIÓN] |
| 5.5 | Generar un código y anularlo; usarlo | Usarlo da el 422 uniforme `syn.activacion.no_valida`. Anular sin código vigente: sin error. | IT-845 (`DELETE`) [PENDIENTE DE FUSIÓN] |
| 5.6 | Con la licencia de PCs llena, generar código sobre una `revocada` | Mismo error que «reactivar». Sobre una `activa` sí se genera. | IT-845, P4 [PENDIENTE DE FUSIÓN] |

## 6. Revocar
| # | Acción | Esperado | Remite a |
|---|---|---|---|
| 6.1 | Con una sesión abierta en la PC B, revocarla desde la PC A | La PC queda `revocada`; sus sesiones quedan cerradas (`pc_revocada`); su petición siguiente da 403 `revocada`; la renovación de su token falla. | IT-846 (PR 737), CA-314-06 [PENDIENTE DE FUSIÓN] |
| 6.2 | Intentar revocar la PC propia | Se rechaza (DEC-091). | DEC-091 |
| 6.3 | Suspender otra PC con sesión abierta | La sesión sigue abierta, pero su petición siguiente da 403 `suspendida`; reactivarla la devuelve. | IT-846 |
| 6.4 | Con la PC revocada, repetir 5.2 | Se autoriza de nuevo con el mismo id y su historial. | IT-845 |

## 7. Pantallas de administración y de teléfonos
| # | Acción | Esperado | Remite a |
|---|---|---|---|
| 7.1 | Administración > PCs: columnas de protección, método y vencimiento del código; botones de editar, anular código, autorizar de nuevo e historial | Coinciden con lo hecho en 5 y 6. | IT-851 (PR 717) [PENDIENTE DE FUSIÓN] |
| 7.2 | Pantalla `/autorizar-equipo` en un teléfono | La contraseña del .p12 se muestra una sola vez y no queda guardada; aviso de «iPhone en otro navegador». | IT-855 [PENDIENTE DE FUSIÓN, aún no se lanza] |
| 7.3 | Autorizar desde el portal una PC de otra sucursal | Se crea la orden y la PC queda autorizada de nuevo. | IT-852 (PR 716) [PENDIENTE DE FUSIÓN] |

## 8. Bitácora
| # | Acción | Esperado | Remite a |
|---|---|---|---|
| 8.1 | Revisar la bitácora tras los pasos 1, 5 y 6 | Hay una entrada por acción de los pasos 1, 5 y 6, con usuario, PC y hora; las acciones son las que la ficha de cada PR declare. | IT-844, IT-845, IT-846 |
| 8.2 | Buscar en la bitácora y en las respuestas de la API el código usado y la huella completa | No aparecen (la huella solo en la bitácora de `autorizar_de_nuevo` por diseño; el código nunca). Anotar cualquier excepción. PASA si no aparecen el código ni la huella completa (salvo la huella en `autorizar_de_nuevo`); FALLA si aparece alguno (anotar la excepción). | IT-845, ADR-018 |

## 9. TPM
| # | Acción | Esperado | Remite a |
|---|---|---|---|
| 9.1 | [ADMIN] [TPM] `Get-Tpm \| fl TpmPresent,TpmReady,ManufacturerVersion`; si `TpmReady` es falso, `tpm.msc` | Anotar. PASA si se anotan `TpmPresent`, `TpmReady` y `ManufacturerVersion`; FALLA si el comando no devuelve datos. | IT-880 B4.1 |
| 9.2 | [USUARIO] [TPM] `certutil -user -store My <huella>` | Con TPM listo: «Microsoft Platform Crypto Provider» y protección «tpm»; sin TPM: «Software Key Storage Provider» y «software». Anotar cuál y por qué. | IT-880 B4.2 |
| 9.3 | `certutil -user -exportPFX My <huella> x.pfx` | Falla (no exportable). Borrar `x.pfx` si existiera. | IT-880 B4.3 |

## 10. PowerShell 7 y reanudación TLS en Windows
| # | Acción | Esperado | Remite a |
|---|---|---|---|
| 10.1 | Instalar PowerShell 7; `pwsh -File W\autorizar-equipo.ps1 ...` como 1.2 y `pwsh -File W\renovar-certificado.ps1` como 4.2 | Igual que en 5.1; `Crear-IdentidadEquipo` usa un `powershell.exe` hijo (rama `Core`). Anotar cambios. | IT-880 B7 |
| 10.2 | [ADMIN] `pktmon start --capture --comp nics -f traza.etl`; 5 conexiones nuevas con la misma identidad; `pktmon stop`; `pktmon etl2pcapng traza.etl -o traza.pcapng`; abrir en Wireshark con filtro `tls.handshake.extensions.pre_shared_key` | La 2.ª y siguientes conexiones muestran la extensión PSK (reanudación) y el servidor registra el certificado de cliente no nulo. Una reanudada con certificado nulo es pérdida de servicio (falla cerrado): marcar FALLA. Alternativa: registro de eventos «Schannel» detallado en el servidor. | IT-842, IT-880 B8 |

## Cierre
- Resultado por sección: ____ de ____ pasos PASA. Todo FALLA se anota con su salida y se manda al coordinador para ficha de corrección.
- Pasos no probados por falta de TPM, dominio o administrador: marcarlos «no probado» con causa; no cuentan como PASA.
- La parte A de IT-880 (lo que se probó sin administrador) está en `docs/iteraciones/IT-880.md` (PR 731); esta guía no la repite.
