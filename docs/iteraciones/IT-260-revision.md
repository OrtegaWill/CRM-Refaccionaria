# IT-260 — revisión acotada (ciclo 1 de 2)

**Veredicto: PASA** (revisión estática de 36947b08, e790afe9 y 2a2be0c0), condicionado a la CI de Linux y Windows en verde.

- **Reserva:** los 12 archivos del cambio desde 768d88fb están en la fila C2-b del plan, los tres `LEEME.md` o la ficha.
- **17 rutas contra la lista:** POS 5 (`RutasDeCobros.cs:26,28`; `RutasDeTurnos.cs:25,26,28`), FIN 7 (`RutasDeConsultas.cs:19,20,22,23,25,26`; `RutasDeCreditos.cs:20`), CRM 5 (`RutasDeCrm.cs:51,54,78,81,118`). Coinciden, sin faltantes ni sobrantes; `/cajas` sin marca (P5). Sin otro cambio de código.
- **Canal y arranque (C2-a, sin cambios):** la marca salta solo el paso 5 y solo en GET; tipo de PC y permiso siguen después.
- **Pruebas §4:** 1, 200 con lectura, negación sin permiso y datos ajenos (POS y CRM por empresa y sucursal; FIN e interacciones por empresa, conducta vigente); 2 y 3, `ExigirRutasNegadasAsync` con conteos 19, 7 y 8; 4, lista literal por módulo; 6, bitácora de `copia=true` (`LecturaHistoricaCajaPruebas.cs`). Todas con límite de tiempo. En turnos, sin permisos da 200 vacío y 404 (rutas de solo sesión), declarado en la ficha.
- **Bloqueantes:** ninguno.
- **Menores:** `GET /fin/saldos-iniciales*` quedan negados por omisión (P1); marcarlos requiere aprobación del dueño.
- **No verificado:** compilación, pruebas (el programador reporta 66/66 y Arquitectura 349/349), mutaciones 5, 7 y 8 (por lectura, las aserciones las detectan) y CI; no se corrió nada por la carga del servidor.
- **Pendiente fuera de esta revisión:** segunda revisión de seguridad (DEC-170, exigida por el plan) y actualizar la rama con main antes de fusionar.

Limpieza: sin procesos ni contenedores propios.
