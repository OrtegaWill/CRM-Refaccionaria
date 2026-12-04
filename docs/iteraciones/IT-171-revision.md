# IT-171 — Revisión (modo acotado, DEC-105)

- **Veredicto: PASA.** Ciclo 1 de 2. HEAD revisado: `92fe4543`. Sin bloqueantes.
- **Condición para fusionar:** CI en verde. Al revisar: 2 en verde, 17 pendientes, 0 fallas. La integración .NET y el frontend no los corrí: **no verificados** hasta la CI.

## Comprobado leyendo diff y código
- Reserva: los archivos del diff están en la ficha.
- Concesión: `DeclaracionVentas.cs:99`, solo Administrador de empresa, Gerente de sucursal y Supervisor. Cajero conserva solo `ven.anticipo.recibir` (`:98`).
- Otra persona: `Core.Aplicacion/Transversales/Autorizaciones.cs:452-466`. La huella liga anticipo, importe y medio (`Ventas.Aplicacion/Anticipos.cs:418-423`); límite del solicitante cero.
- Aislamiento: la solicitud se resuelve filtrando empresa y sucursal de la sesión con `FOR UPDATE`; el anticipo, igual (`Anticipos.cs:10-12` del bloque `CargarAsync`).
- Instalación existente: `RegistroDePermisos` corre al arrancar, también en «solo verificar» (`MigracionesAlArrancar.cs`), y solo concede a `es_semilla = 1`. Las copias no cambian. Sin migración: correcto.
- Banderas: `entorno.ts` con `anticipos: true` y `fis: false`; `banderas.prueba.mjs` lo exige. La ruta `/ventas/anticipos` sigue pidiendo `ven.anticipo.recibir` (`ventas/rutas.ts:41-46`); venta y pendientes exigen además el permiso.
- Recorridos: `preparar-web.mjs` acepta la bandera en `true`; `menus` no trae lista fija de secciones. Los recorridos no se corrieron.
- Pruebas nuevas: literales propios; gerente y supervisor cruzados, propia 422, cajero 403, instalación existente.
- Mutaciones: no repetí ninguna; constan 3 de 3 en el reporte del programador.

## Menores y avisos (no bloquean)
1. `core.autorizacion.autoautorizacion_permitida` (nivel empresa, por omisión `false`; `core/0005:418`): si una empresa lo enciende, gerente y supervisor pueden pedir y autorizarse la devolución de un anticipo, también en dinero y sin tope. Antes solo el administrador. Es BR-CORE-011; si D-04 debe valer siempre, lo decide Ortega.
2. Al desplegar: agregar el permiso a las copias de Gerente y Supervisor que ya existan.
3. `refaccionarias-platform/docs/09-testing/matriz-trazabilidad.md:177` aún dice `anticipos` apagada en producción (fuera de la reserva; lo actualiza el coordinador).
4. `herramientas/recorrido/preparar-web.mjs:33`: el parámetro y el comentario de `anticipos` quedan redundantes.
5. La prueba nueva no ejerce un autorizador de otra sucursal; el filtro es código de CORE que no cambió.
6. Falta la segunda revisión de seguridad y dinero (DEC-170).

Limpieza: sin procesos ni contenedores propios.
