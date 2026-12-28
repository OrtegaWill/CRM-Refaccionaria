# Instalar el servidor de sucursal en una PC con Windows

Guía para quien instala y no programa. Resume los pasos; el detalle técnico está en `refaccionarias-platform/instalador/LEEME.md` (dentro del paquete: `LEEME.md`).

**Regla para todos los pasos:** si no ve lo «Esperado», anote el mensaje **exacto** (los errores empiezan con `ERROR:`) y avise. No repita el mismo paso más de dos veces.

Los valores de los ejemplos (`Sucursal Ejemplo`, `S1`, `servidor-ejemplo`, `192.168.1.10`) son inventados. Use los de su negocio y no los publique.

## Antes de empezar

Palabras que verá:

- **PowerShell:** la ventana de Windows donde se escriben órdenes.
- **SHA-256** (o «suma», o «huella»): una cadena larga que identifica el contenido exacto de un archivo. Si dos cadenas son iguales, el contenido es el mismo.
- **Certificado:** el documento digital con el que el servidor demuestra a las otras PCs que es él, para que la conexión sea segura (HTTPS).
- **Autoridad local:** el certificado principal que crea el instalador para su sucursal. Las PCs deben confiar en él.
- **Puerto:** el número por el que las PCs llegan al servidor. Si no se indica, es el 443.

Necesita:

- Los archivos `plataforma-<versión>-win-x64.zip` y `plataforma-<versión>-win-x64.zip.sha256`.
- Una PC con Windows 10, Windows Server 2016 o posterior, de 64 bits, y una cuenta de administrador.
- El componente de Microsoft «Visual C++ Redistributable 2015-2022 (x64)» instalado.
- Internet para que el instalador baje MySQL (la base de datos). Sin internet, pida ayuda técnica: hay que pasar el archivo que indica `descargas.txt` con `-PaqueteMysql`.
- Los datos del negocio: nombre de la organización, razón social, identificador fiscal, nombre y código de la sucursal (1 a 7 letras o números), zona horaria, si los precios incluyen impuesto, y el nombre del primer administrador. **No invente ninguno.**
- El nombre de la PC servidor o su dirección IP (idealmente fija), tal como la escribirán las otras PCs.
- Papel y lápiz.

## Paso 1. Comprobar el paquete

Ponga los dos archivos en una misma carpeta, abra PowerShell en ella y escriba:

```powershell
Get-FileHash .\plataforma-<versión>-win-x64.zip -Algorithm SHA256
Get-Content .\plataforma-<versión>-win-x64.zip.sha256
```

- **Esperado:** la cadena de la columna `Hash` es igual a la primera cadena del archivo `.sha256`. Las mayúsculas y minúsculas no importan.
- **Si no coincide:** no use el paquete. Anote y avise; vuelva a obtenerlo (no más de dos veces).

## Paso 2. Descomprimir y abrir PowerShell como administrador

1. Descomprima el `.zip`.
2. Busque PowerShell en el menú Inicio, clic derecho, «Ejecutar como administrador».
3. Entre a la carpeta donde está `instalar.ps1` (por ejemplo `cd C:\Instalador\plataforma-<versión>-win-x64`).
4. Escriba `Set-ExecutionPolicy -Scope Process Bypass` para permitir los guiones solo en esta ventana.

- **Esperado:** el título de la ventana dice «Administrador» y `dir` muestra `instalar.ps1`, `confiar-pc.ps1`, `LEEME.md` y las carpetas `servidor` y `lib`.
- **Si no coincide:** anote el mensaje exacto y avise; no repita más de dos veces.

## Paso 3. Instalar

Cambie los valores por los suyos y pegue la orden completa. El acento grave (`` ` ``) al final de cada renglón une las líneas: no deje espacios después de él.

```powershell
.\instalar.ps1 -Modo 2 `
  -SucursalNombre "Sucursal Ejemplo" -SucursalCodigo S1 `
  -Direccion "servidor-ejemplo,192.168.1.10" `
  -Organizacion "<su organización>" -RazonSocial "<su razón social>" `
  -IdentificadorFiscal "<su identificador fiscal>" `
  -ZonaHoraria America/Mexico_City -PreciosConImpuesto si `
  -AdminNombreAcceso admin -AdminNombre "<nombre del administrador>" `
  -PrimeraPcNombre "Caja 1" -PrimeraPcTipo caja
```

| Parámetro | Qué es |
|---|---|
| `-Modo 2` | Base limpia con los catálogos del SAT. `1` es base limpia sin ellos. No use `3` (es una demostración con datos ficticios). |
| `-SucursalNombre` | Nombre de la sucursal. |
| `-SucursalCodigo` | Código corto: 1 a 7 letras o números, sin espacios. Va al inicio de los folios. |
| `-Direccion` | Nombre y/o IP con que las PCs abrirán la aplicación; varios, separados por coma. |
| `-Organizacion` | Nombre de su organización. |
| `-RazonSocial` | Razón social de la empresa. |
| `-IdentificadorFiscal` | Identificador fiscal de la empresa. |
| `-ZonaHoraria` | Zona horaria de la sucursal, escrita como en el ejemplo. |
| `-PreciosConImpuesto` | `si` o `no`, en minúsculas. |
| `-AdminNombreAcceso` | Usuario con el que entrará el primer administrador. |
| `-AdminNombre` | Nombre de esa persona. |
| `-PrimeraPcNombre` | Nombre de la primera PC que va a activar. |
| `-PrimeraPcTipo` | `caja`, `mostrador`, `almacen`, `administracion` o `taller` (sin acentos). |

Si su moneda no es el peso mexicano (`MXN`), agregue `-Moneda` con el código de tres letras. Si otro programa usa el puerto 443, agregue `-Puerto` con otro número.

**Antes de pulsar Enter:** tenga papel a la mano. La instalación muestra datos que **no se vuelven a mostrar**. No cierre la ventana.

- **Esperado:** primero `Instalación nueva de la versión ...` y varios avisos de avance (MySQL, autoridad local, certificado, `Cortafuegos de Windows: puerto 443 abierto.`).
- **Si no coincide:** anote el mensaje exacto y avise; no repita más de dos veces. Mensajes frecuentes:

| Mensaje (inicio) | Qué hacer |
|---|---|
| `Se necesitan permisos de administrador` | Repita el paso 2. |
| `Faltan parámetros:` | Agregue los que nombra. |
| `El paquete está alterado o incompleto` | Repita los pasos 1 y 2 con un paquete nuevo. |
| `El puerto ... está ocupado por otro programa` | Avise; puede usarse `-Puerto`. |
| `El puerto ... (MySQL) está ocupado` | Avise; hay otro MySQL u otro programa. |
| `A MySQL le falta el Visual C++ Redistributable` | Instale ese componente y repita. |
| `No se pudo descargar MySQL` | Revise internet o pida `-PaqueteMysql`. |
| `SPEC-INS-001 §5.1:` | La base ya tiene datos. No agregue ninguna opción por su cuenta: avise. |

## Paso 4. Anotar lo que muestra al terminar

| En pantalla | Qué hacer |
|---|---|
| `Contraseña temporal:` (bajo `Primer administrador`) y `Vence:` | Anótela **en papel**. Vence en 48 horas y se cambia al entrar. |
| `Código de activación:` (8 dígitos) | Es de un solo uso y vence en **15 minutos**. Anótelo en papel. |
| `Instalación terminada. ... https://servidor-ejemplo:443/` | Anote la dirección. |
| `Huella SHA-256 de la autoridad` | Anótela completa; se usa en cada PC. |
| `Certificado del servidor vigente hasta el AAAA-MM-DD (autoridad local: hasta el ...)` | Anote las dos fechas. El certificado del servidor se renueva solo. |

**Nunca** tome fotos ni guarde en archivos, correo o mensajes la contraseña temporal ni el código.

Son normales estos avisos: `Sin -RespaldoDestino: no se programa respaldo` y `Sin clave pública de versiones`. El respaldo diario se puede programar después volviendo a correr el instalador (LEEME, «Respaldo programado y restauración»).

- **Esperado:** aparece `Instalación terminada.` y los datos de la tabla. La ventana no muestra `ERROR:`.
- **Si no coincide:** anote el mensaje exacto y avise; no repita más de dos veces.
  - Si ve `AVISO: CATÁLOGOS SAT PENDIENTES`, la instalación quedó hecha: guarde la orden que trae ese aviso y avise.
  - Si al repetir dice `Ya estaba configurado`, la contraseña temporal **no** vuelve a salir: avise.
  - Si el código venció, pida otro. En el servidor, como administrador: `C:\Plataforma\comando.ps1 codigo-primera-pc --nombre "Caja 1" --tipo caja --sucursal S1`. Si la sucursal ya tiene una PC activa, pide `--confirmar`.

El instalador comprueba el servidor desde la propia PC; no comprueba que las otras PCs lleguen a ese nombre o IP. Eso se ve en el paso 5.

## Paso 5. Preparar cada PC

1. En el servidor (PowerShell como administrador), copie **solo** el certificado público a una memoria USB (ejemplo, unidad `E:`): `Copy-Item C:\Plataforma\pki\autoridad-local.crt E:\`. No copie nunca la carpeta `secretos`: la llave de la autoridad no sale del servidor.
2. En la PC, necesita `autoridad-local.crt`, `confiar-pc.ps1` y la carpeta `lib` del paquete (el guion la usa).
3. En PowerShell como administrador, en la carpeta donde está `confiar-pc.ps1`:

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\confiar-pc.ps1 -Archivo .\autoridad-local.crt -Huella "AA:BB:..."
```

Ponga en `-Huella` la que anotó en el paso 4.

- **Esperado:** `Listo: esta PC confía en la autoridad local de la sucursal.`
- **Si no coincide** (por ejemplo `La huella no coincide con la esperada; no se instala.`): no continúe; anote y avise. No repita más de dos veces.

4. Autorice la PC con el código, siguiendo `docs/guias/autorizar-equipos.md`. Esa parte se hace **sin** «Ejecutar como administrador». Si usa un puerto distinto de 443, la dirección lo lleva: `https://servidor-ejemplo:<puerto>`.

- **Esperado:** `Equipo autorizado` y, al abrir la dirección, el inicio de sesión sin advertencias.
- **Si no coincide:** anote el mensaje y el código de salida (la guía de autorización tiene la tabla) y avise; no repita más de dos veces.

## Paso 6. Comprobar la instalación

Siga `docs/guias/lista-verificacion-post-instalacion.md`. En Windows, con los valores de fábrica, el servicio (el programa que corre solo en segundo plano) se llama `PlataformaSucursal` y el de la base `PlataformaSucursal-mysql`, aunque la lista escriba `plataforma-sucursal`:

```powershell
Get-Service PlataformaSucursal, PlataformaSucursal-mysql
```

- **Esperado:** los dos dicen `Running`.
- **Si no coincide:** anote el mensaje exacto y avise; no repita más de dos veces.

El guion de prueba rápida después de instalar (IT-931) todavía no está en el paquete. [PENDIENTE DE FUSIÓN, PR 786]

## Reinstalar o actualizar

Use la sección «Reinstalar y actualizar» del `LEEME.md` y, cuando exista, `docs/guias/actualizar-sucursal.md` [PENDIENTE DE FUSIÓN, PR 789]. Se corre `instalar.ps1` con los mismos datos.

**Si cambia el puerto:** al reinstalar con otro `-Puerto`, el instalador abre el puerto nuevo en el cortafuegos (el filtro de conexiones de Windows) pero **no cierra el anterior**: queda abierto. Es un defecto conocido, sin corregir. Avise y pida que se quite la regla vieja. Para verlas, como administrador: `Get-NetFirewallRule -DisplayName "PlataformaSucursal HTTPS *"`. Para quitar la del puerto anterior (ejemplo, 443): `Remove-NetFirewallRule -DisplayName "PlataformaSucursal HTTPS 443"`. Además, las PCs deben usar la dirección con el puerto nuevo.

## Desinstalar sin borrar los datos

En PowerShell como administrador, en la carpeta del paquete:

```powershell
.\desinstalar.ps1
```

Quita los servicios, las tareas programadas y las reglas del cortafuegos. Conserva la base de datos, los respaldos, las contraseñas y la autoridad local en `C:\Plataforma`. **No agregue `-BorrarTodo`:** borra todo, incluida la base.

- **Esperado:** `Servicios y regla de cortafuegos quitados. Se conservan los datos, ...`
- **Si no coincide:** anote el mensaje exacto y avise; no repita más de dos veces.
