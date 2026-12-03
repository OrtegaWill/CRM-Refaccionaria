# Guía de instalación de prueba en Windows

Para instalar el sistema en una PC con Windows 10 u 11 de 64 bits, con datos de ensayo. La escribió el aprobador a partir de los guiones reales (versión `fc5c51a`). El detalle técnico está en `refaccionarias-platform/instalador/LEEME.md`.

## Antes de empezar

- Cuenta de administrador e internet.
- Visual C++ Redistributable 2015-2022 x64, de Microsoft.
- Puertos 443 y 3306 libres.

## Instalar

1. Descargue «paquetes» de la corrida del instalador en GitHub Actions (hay que iniciar sesión; se conserva 3 días). Dentro viene `plataforma-…-win-x64.zip`: extráigalo en `C:\Instalar`.
2. Para usarlo desde otras PCs, anote su dirección IPv4 con `ipconfig` (ejemplo: 192.168.1.50).
3. Abra PowerShell con «Ejecutar como administrador» y entre a la carpeta que contiene `instalar.ps1`:
   `cd C:\Instalar\plataforma-…-win-x64`
4. `Set-ExecutionPolicy -Scope Process Bypass -Force` (se repite en cada ventana nueva).
5. En una sola línea, con su IP:

   ```powershell
   .\instalar.ps1 -SucursalNombre "Matriz" -SucursalCodigo S1 -Direccion "localhost,192.168.1.50" -Organizacion "Ensayo" -RazonSocial "Refacciones de Ensayo" -IdentificadorFiscal XAXX010101000 -Moneda MXN -ZonaHoraria America/Mexico_City -PreciosConImpuesto si -AdminNombreAcceso admin -AdminNombre "Administrador" -PrimeraPcNombre "Mi PC" -PrimeraPcTipo administracion
   ```

6. Al ver «Instalación terminada», anote la contraseña temporal (vale 48 horas), el código de la PC (vale **15 minutos**) y la huella SHA-256.
7. `.\confiar-pc.ps1 -Archivo C:\Plataforma\pki\autoridad-local.crt`. Compare la huella y escriba `si`.
8. Abra `https://localhost` en Edge o Chrome. Escriba el código, entre con `admin` y cambie la contraseña (de 4 a 8 caracteres, sin la palabra «admin»).

## Primeros pasos

Siga la [guía de prueba](guia-de-prueba.md): ahí están, en orden, los usuarios, el almacén, los productos, los clientes y las existencias de ensayo, y un día completo de operación. «Sin respaldo» en rojo es normal en una prueba.

La PC se instala con tipo `administracion`, que abre todas las pantallas; así una sola PC sirve para probar todos los papeles (se cambia de persona con **Cerrar sesión**).

## Otra PC

En Administración → PCs, registre la PC y genere su código. Copie a la otra PC la carpeta del paquete y `autoridad-local.crt`, **nunca la carpeta `secretos`**. Haga ahí los pasos 4 y 7 con la ruta copiada y abra `https://192.168.1.50`.

## Desinstalar

Desde la carpeta del paquete: `.\desinstalar.ps1` conserva los datos; `.\desinstalar.ps1 -BorrarTodo -ConfirmoBorrarTodo` borra todo. El certificado se quita a mano en `certlm.msc`.

## Problemas probables

| Mensaje | Solución |
|---|---|
| Puerto ocupado | Agregue `-Puerto 8443` y abra `https://localhost:8443`. Si es el de MySQL, `-MysqlPuerto 3307` |
| Falta Visual C++ Redistributable | Instale el 2015-2022 x64 y repita el paso 5 |
| Código vencido | `C:\Plataforma\comando.ps1 codigo-primera-pc --nombre "Mi PC 2" --tipo administracion --sucursal S1`, con **otro nombre** |

## Sin probar todavía

Windows 10 u 11 de escritorio (la CI usa Windows Server), otra PC por IP, antivirus, usuarios de Windows con acentos o espacios, y el reinicio del equipo.
