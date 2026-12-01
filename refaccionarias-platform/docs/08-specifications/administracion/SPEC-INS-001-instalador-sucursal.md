# SPEC-INS-001 — Instalador del servidor de sucursal

| | |
|---|---|
| Módulo | Transversal (operación) |
| Entrega | E1 |
| Estado | **Aprobada** el 2026-12-01 por el dueño del producto (DEC-111) |
| Depende de | SPEC-CORE-001, SPEC-SYN-001 |
| Decisiones | ADR-003, ADR-014 (D5, «solo verificar»), ADR-016 §10 (HTTPS local); DEC-085 (Windows y Linux); DEC-101; NFR-COM-02 |

## 1. Objetivo

Que una sucursal se instale y se actualice de forma repetible, en Windows o en Linux, sin depender de internet, y que sus PCs de mostrador se conecten por HTTPS para poder activarse con su par de claves.

## 2. Alcance

**Incluye:**
- **Paquete de la versión:** el servidor .NET publicado de forma autocontenida para `win-x64` y para `linux-x64`, la aplicación web compilada y los guiones de migración.
- **Guion de instalación repetible:** PowerShell para Windows y bash para Linux.
- **MySQL 8.4:**
  - instalado por el guion, o uno que ya exista, con su usuario de aplicación;
  - la contraseña se genera al instalar y se guarda protegida (DPAPI en Windows; archivo con permisos 600 en Linux), **nunca en el repositorio**.
- **Servicio del sistema:** servicio de Windows o unidad de systemd.
- **Migraciones:**
  - la instalación aplica las pendientes;
  - en operación normal, el servidor arranca en «solo verificar».
- **Certificado local:**
  - una autoridad propia de la sucursal y un certificado del servidor con su nombre y su IP en la red local;
  - Kestrel sirve por HTTPS;
  - la aplicación web se sirve desde el mismo servidor (mismo origen).
- **Confianza en las PCs:** un guion por sistema operativo que instala la autoridad local en el almacén de confianza de la PC, y su instructivo.
- **Primera configuración:**
  - el instalador llama a `codigo-primera-pc` y muestra el código;
  - `desbloquear-usuario` queda documentado (DEC-101).
- **Actualización:** con la misma versión no cambia nada (idempotente). Una versión nueva hace respaldo previo, migra y reinicia el servicio. Si la migración falla, restaura.
- **Desinstalación:** conserva los datos y el respaldo, salvo que se pida lo contrario de forma explícita.

**No incluye:**
- actualización automática desde el central (V1);
- consola central (V1);
- respaldo programado completo y sus metas (DP-23, pendiente). Aquí solo se hace el respaldo previo a la actualización.

## 3. Requisitos y reglas

NFR-COM-02 (Windows y Linux); ADR-016 §10 (HTTPS local); `04-architecture/arquitectura-local-first.md` §7 (paquete único, guion repetible y certificado local); BR-CORE-001 (organización, empresa y sucursal desde el asistente o el SQL inicial).

## 4. Parámetros del instalador

- `--sucursal-nombre`
- `--direccion` (nombre o IP en la red local)
- `--puerto` (443 por omisión)
- `--mysql existente|instalar`
- `--carpeta`

Los datos del negocio (organización, empresa y sucursal) **no se inventan**: se capturan al instalar o vienen del asistente de primera configuración, que está pendiente en SPEC-CORE-001.

## 5. Validaciones

- La instalación se niega si el puerto está ocupado, si no hay permisos de administrador o si el sistema no está soportado.
- El certificado debe incluir el nombre y la IP con los que las PCs abren la aplicación.
- La instalación termina con una comprobación:
  - `GET /core/salud` responde `ok`;
  - el servicio arranca solo después de reiniciar;
  - la aplicación web responde por HTTPS.

## 6. Seguridad

- Las contraseñas y llaves privadas solo viven en el servidor, protegidas.
- La llave de la autoridad local no sale del servidor; a las PCs solo va su certificado público.
- No hay secretos en el paquete ni en el repositorio.
- Los guiones no desactivan el cortafuegos: abren solo el puerto elegido.

## 7. Pruebas

- **Instalación limpia y reinstalación idempotente en Linux:** en un contenedor de la CI.
- **Instalación en Windows:** en un ejecutor `windows-latest` de la CI, con el servicio y HTTPS.
- **Actualización con datos:** respaldo, migración y verificación.
- **Confianza:** una petición HTTPS con el certificado de la autoridad local responde sin advertencia.

## 8. Plan técnico

| Elemento | Detalle |
|---|---|
| Carpeta | `refaccionarias-platform/instalador/` (`windows/`, `linux/`, `comun/`) |
| Servidor | Servir la aplicación web desde `wwwroot` con respaldo a `index.html`, y HTTPS con certificado configurable. Es un cambio en el anfitrión (`Anfitrion.Sucursal`) |
| CI | Workflow `instalador.yml`: corre al marcar el pull request como listo (DEC-109) |
| Documentación | `instalador/LEEME.md`, con la instalación, la confianza en las PCs, la actualización y la recuperación |

## 9. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-12-01 | Aprobada (DEC-111) |
