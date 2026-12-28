# Autorizar una Mac como puesto de trabajo

Guía de IT-861, parte A (DEC-316, ADR-018; enmienda de SPEC-SYN-001 §6.1). Es la versión para Mac de `autorizar-equipos.md` (PC con Windows): el administrador hace lo mismo; cambia lo que se hace en el equipo. Los ejemplos usan `https://sucursal.local:8443` y un código inventado.

> **Antes de usarla:** el servidor acepta la protección `enclave` solo después de la parte B de IT-861 (migración de `syn`). Hasta entonces responde 400 y el guion sale con código 5; borra la identidad recién creada y dice que el servidor puede no aceptar aún este tipo de protección: **no pida otro código** hasta confirmar con el administrador que el servidor está actualizado (el servidor responde igual a un código inválido y a una protección no admitida, así que el guion no puede distinguirlos; la protección no admitida no gasta el código). Si usó `--autoridad`, la confianza en el servidor sí quedó instalada (se quita con `limpiar`).

## Cómo funciona

- La Mac crea su identidad con la llave dentro del **Secure Enclave** (`sc_auth`, tipo `p-256-ne`): no se puede exportar ni copiar a otra Mac. El certificado vence en 9999 y lo firma un emisor temporal cuya llave se borra al instante (así se probó en la fase 0, M1).
- El servidor guarda solo la **huella** del certificado, que toma de la conexión TLS.
- **Sin Secure Enclave no se autoriza**: en la fase 0 la llave guardada en el llavero se pudo exportar aunque se importó con `-x`, y no hay otra forma probada de evitarlo. El guion lo dice y sale con código 6. Las Mac con Apple silicon o con chip T2 sí lo tienen.

## En la Mac

Requisitos: la cuenta de siempre de la Mac, la pantalla desbloqueada (con la pantalla bloqueada el Secure Enclave no responde) y la carpeta `mac` del instalador (`autorizar-equipo.sh` y `lib/conexion.js`).

1. Abra Terminal con la cuenta de siempre. **No** use `sudo`.
2. Corra, con la dirección que le dieron; el guion le **pedirá el código sin mostrarlo** en pantalla:

```bash
./autorizar-equipo.sh --direccion https://sucursal.local:8443
```

También puede darlo por la entrada estándar (por ejemplo `pbpaste | ./autorizar-equipo.sh --direccion ...`). La opción `--codigo` existe pero es **insegura**: el código queda en el historial de la terminal y en la lista de procesos (`ps`); el guion lo avisa. No la use.

Si la Mac todavía no confía en el servidor, agregue la autoridad **y su huella** (las muestra el instalador del servidor); se pedirá una vez la contraseña de un administrador:

```bash
./autorizar-equipo.sh --direccion https://sucursal.local:8443 --autoridad autoridad-local.crt --huella AA:BB:...
```

3. El guion revisa la autoridad (un solo certificado, sin llave, que sea autoridad y con esa huella), la instala con `security add-trusted-cert`, comprueba que la Mac confía en el servidor, crea la identidad y activa la Mac. Muestra «Equipo autorizado (protección: enclave)» y los primeros 8 caracteres de la huella. El código solo se ve con sus dos últimos dígitos.
4. Deja dicho a Safari (preferencia de identidad del llavero, M4) y a Chrome (política `AutoSelectCertificateForUrls` del usuario, M3) que usen solos el certificado de esa dirección.
5. Cierre Safari y Chrome con **Cmd+Q**. Se abre la dirección y aparece el inicio de sesión.

Opcional: `--nombre <texto>` cambia el nombre con que la Mac se presenta (por omisión, el nombre de la Mac).

### Códigos de salida

| Código | Mensaje | Qué hacer |
|---|---|---|
| 0 | Equipo autorizado | Nada |
| 1 | La dirección debe ser `https://<servidor>:<puerto>` (sin `"`, `<`, `>`, `&`, `\`) / El código son 8 dígitos / falta `--huella` | Corregir lo escrito |
| 2 | Use la cuenta de siempre de esta Mac, sin sudo | Correrlo sin `sudo`. El código no se usó |
| 3 | Se canceló el permiso de administrador | Volver a correrlo y dar la contraseña. El código sigue vigente |
| 4 | Esta Mac no confía en el servidor | Dar `--autoridad` y `--huella`. El código no se usó |
| 5 | El servidor no aceptó el código (409 u otro) | Pedir otro código. Se borró la identidad recién creada |
| 5 | Respondió 400: código inválido **o** protección aún no admitida | No pedir otro código todavía: confirmar que el servidor está actualizado (parte B) |
| 5 | Falla local (`SIN_IDENTIDAD`, `SIN_CUERPO`) o sin respuesta del servidor | Volver a correr; si se repite, avisar al soporte con el mensaje completo. El código no se gastó |
| 6 | No se pudo crear la identidad (o la Mac no tiene Secure Enclave) | Avisar al soporte con el mensaje completo |
| 7 | La autoridad no pasó la revisión, no se pudo anotar el registro, o falló la limpieza | Revisar el archivo y la huella; avisar al soporte |

## Qué se sabe de la fase 0 (Mac, 2026-12-26)

- Safari y Chrome entran sin preguntar con la preferencia y la política; tras **reiniciar la Mac**, Safari puede preguntar **una vez** qué certificado usar: elija el que empieza con el nombre de la Mac y pulse Continuar.
- Si en la Mac hay **otro certificado de cliente**, Safari y Chrome muestran la ventana de selección aunque haya política; «Cancelar» deja la página sin certificado.
- Pendientes (diferidas): cuenta estándar (M2), cambio de contraseña (M6) y otra sesión de usuario (M8).

## Autorizar de nuevo y deshacer

- **De nuevo:** el administrador genera otro código sobre el mismo equipo y se corre el mismo comando. El guion borra las identidades anteriores de **esa** dirección (nunca la nueva ni las de otras direcciones).
- **Registro de la confianza:** se anota antes de instalarla y no se duplica si se corre dos veces con la misma autoridad; si la instalación falla, se revierte. `limpiar` tolera que el certificado ya no esté.
- **Interrupción:** con Ctrl+C o `kill` durante la autorización se borra la identidad aún no activada y los archivos temporales.
- **Deshacer:** `./autorizar-equipo.sh limpiar --direccion https://sucursal.local:8443` borra la identidad de esa dirección, la preferencia, **solo su** entrada de la política de Chrome y la confianza que el guion instaló (pide contraseña de administrador). Después, revoque el equipo en Administración.

## Pruebas

`instalador/pruebas/probar-autorizar-equipo-mac.sh` (macOS, sin red ni servidor; `sc_auth`, `sudo` y la conexión son dobles).
