# Usuarios y accesos de la demostración (D1, IT-443)

Sin contraseñas en el repositorio: las definitivas las genera el preparador al instalar (IT-445) y se muestran una vez.

| Usuario | Rol (copia del semilla) | Alcance | Estado |
|---|---|---|---|
| demo.admin | Administrador de empresa | empresa | activo |
| demo.gerente | Gerente de sucursal | sucursal | activo |
| demo.cajero1, demo.cajero2 | Cajero | sucursal | activo |
| demo.vendedor | Vendedor | sucursal | activo |
| demo.almacenista | Almacenista | sucursal | activo |
| demo.comprador | Comprador | empresa (el rol lo exige) | activo |
| demo.administrativo | Administrativo | sucursal | activo |
| demo.asesor | Asesor de servicio | sucursal | activo (taller, §2 bis) |
| demo.jefetaller | Jefe de taller | sucursal | activo (taller, §2 bis) |
| demo.mecanico1 | Mecánico | sucursal | activo (técnico DEMO, taller) |
| demo.mecanico2 | Mecánico | sucursal | activo (técnico DEMO, taller) |
| demo.vendedor2 | Vendedor | sucursal | desactivado (401 al entrar) |

PCs: `DEMO Caja 1`, `DEMO Caja 2`, `DEMO Mostrador` y `GENERADOR DEMO` (sus llaves se descartan al terminar; en la máquina de la demo se activa una PC nueva con `codigo-primera-pc --confirmar`).
