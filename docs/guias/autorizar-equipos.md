# Autorizar una PC con Windows

Guía de IT-849 (DEC-314, ADR-018; enmienda de SPEC-SYN-001 §5, §6.1 y §8). Sirve para dar de alta una PC de la sucursal y para **autorizarla de nuevo**. Los teléfonos y tabletas (IT-856) y la Mac (IT-861) tendrán su propia sección cuando esas fichas la agreguen.

Los ejemplos usan `https://sucursal.local:8443` y un código inventado. Use la dirección real de su sucursal; no la publique.

## Cómo funciona, en pocas palabras

- La PC crea su **propia identidad** (un certificado). La llave nace en la PC, **no se puede exportar** y, si la PC tiene TPM, queda dentro de él. No se guarda en ningún archivo.
- El servidor guarda solo la **huella** de ese certificado. Cuando la PC abre la aplicación, el navegador presenta el certificado solo y el servidor reconoce el equipo.
- El **código** de 8 dígitos sirve para una sola autorización, dura 15 minutos y se usa una sola vez.

## 1. Qué hace el administrador

1. Da de alta el equipo y genera su código en Administración, con el permiso `syn.dispositivo.administrar`: nombre de la PC y tipo (caja, mostrador, almacén, administración o taller).
2. Para la **primera PC** de la sucursal, que todavía no tiene a nadie que entre a Administración, el código se genera en el servidor con `codigo-primera-pc` (ver la guía de instalación).
3. Le entrega el código a quien está frente a la PC, por un medio que no deje el código escrito en un lugar público.
4. Si la PC ya existe y hay que **autorizarla de nuevo**, genera otro código sobre el mismo equipo (puede estar pendiente, activa o revocada; una **suspendida** primero se reactiva o se revoca).

## 2. Qué se hace en la PC

Requisitos: la cuenta de Windows **de siempre** de esa PC (la que abre el escritorio todos los días) y la carpeta del instalador con `autorizar-equipo.ps1` y `confiar-pc.ps1`.

1. Abra PowerShell de forma normal. **No** use «Ejecutar como administrador».
2. Corra, con la dirección y el código que le dieron:

```powershell
.\autorizar-equipo.ps1 -Direccion https://sucursal.local:8443 -Codigo 12345678
```

Si esta PC todavía no confía en el servidor, agregue la autoridad **y su huella** (las muestra el instalador del servidor). `-Autoridad` exige `-Huella`: sin ella el guion se detiene con código 1, porque no se instala una confianza que no se pueda verificar. La ruta puede ser relativa o tener espacios; el guion la convierte en ruta completa antes de pedir el permiso de administrador:

```powershell
.\autorizar-equipo.ps1 -Direccion https://sucursal.local:8443 -Codigo 12345678 -Autoridad .\autoridad-local.crt -Huella "AA:BB:..."
```

3. Windows pide **un solo permiso de administrador**. Es para instalar la confianza en el servidor y para decirle a Edge y a Chrome que elijan solos el certificado de la PC. No borra lo que ya estuviera configurado.
4. El guion crea la identidad, activa la PC y muestra «Equipo autorizado» con la protección obtenida: `tpm` o `software`. El código solo se ve con los dos últimos dígitos.
5. Cierre **todas** las ventanas de Edge y de Chrome. El guion no las cierra por usted. Se abre la dirección y aparece el inicio de sesión.

Opcional: `-Nombre <texto>` cambia el nombre con que la PC se presenta al servidor (por omisión, el nombre de la PC).

### Mensajes y códigos de salida

| Código | Mensaje | Qué hacer |
|---|---|---|
| 0 | Equipo autorizado | Nada |
| 1 | La dirección debe ser `https://<servidor>:<puerto>` / El código son 8 dígitos | Corregir lo escrito |
| 2 | Use la cuenta de Windows de siempre de esta PC | Cerrar sesión y entrar con la cuenta de siempre; sin «Ejecutar como administrador». El código **no se usó** |
| 3 | Se canceló el permiso de administrador | Volver a correr el guion y aprobar el permiso. No se cambió nada y el código sigue vigente |
| 4 | Esta PC no confía en el servidor | Dar `-Autoridad` y `-Huella`, o instalar la confianza con `confiar-pc.ps1`. El código **no se usó** |
| 5 | El servidor no aceptó el código | Pedir otro código al administrador (vencido, usado, anulado, equivocado o con demasiados intentos). Se borró la identidad que se acababa de crear |
| 6 | No se pudo crear la identidad de esta PC | Avisar al soporte con el mensaje completo |
| 7 | La preparación terminó con error | Avisar al soporte con el mensaje completo. El código no se usó |

## 3. Qué pasa si…

Es la tabla de la enmienda §8, columna «PC con Windows».

| Qué pasa | Resultado |
|---|---|
| Borrar los datos del navegador, cerrar o reiniciar | La PC sigue autorizada |
| Entrar con otra cuenta de Windows | No entra: vuelva a la cuenta de siempre |
| Formatear, restablecer Windows, quitar el certificado, cambiar de equipo, cambiar la tarjeta madre o borrar el TPM | Hace falta un código nuevo: **autorizar de nuevo** |
| Cambia la IP o la dirección del servidor | Sigue, si el certificado del servidor cubre la dirección nueva |
| Se renueva el certificado del servidor | Sigue |
| La sucursal no tiene internet | Sigue: se valida contra el servidor de la sucursal |
| Sucursal caída, emergencia contra el central | No abre sesión de emergencia hasta la fase 3 |

## 4. Autorizar de nuevo

1. El administrador genera un código sobre **el mismo equipo**.
2. En la PC se corre el mismo comando de la sección 2 con el código nuevo.
3. Al usarlo, la PC conserva su nombre, tipo, caja e historial y queda con la huella nueva. La huella anterior deja de entrar y queda en la bitácora. El guion también borra la identidad anterior de esa dirección en la cuenta (nunca la recién creada ni las de otras direcciones).
4. Una PC del **método anterior** (la que entraba con una llave guardada en el navegador) sigue entrando hasta que se autorice de nuevo. Si la misma PC aparece varias veces, una por navegador, se autoriza de nuevo una y el administrador revoca las demás.

## 5. Si algo sale mal y hay que deshacerlo

En la PC:

1. Borrar el certificado con `O=Plataforma-Equipos` de la lista de certificados personales de la cuenta (`certmgr.msc`).
2. Quitar la entrada agregada de `AutoSelectCertificateForUrls` (en Edge y en Chrome) con permiso de administrador. Las otras entradas no se tocan.
3. Revocar el equipo en Administración.

La confianza que instala `confiar-pc` se puede quedar: es la de siempre.
