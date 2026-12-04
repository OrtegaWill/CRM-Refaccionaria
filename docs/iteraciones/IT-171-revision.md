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

## Segunda revisión (DEC-170, seguridad y dinero) — 2026-12-04

- **Veredicto: PASA.** HEAD `51259aed` (código igual a `92fe4543`). Sin bloqueantes en el código. Solo lectura; no corrí pruebas: integración y frontend **no verificados** hasta la CI (al revisar: 2 en verde, 17 pendientes).

**Comprobado (lo que la primera no cubrió)**
- Reintentos y respuesta perdida: misma clave, respuesta guardada; otra clave, el `pagoId` ya existe y responde 409 (`Caja.Aplicacion/Reembolsos.cs:77-82`); la devolución repetida, por `devolucionId` (`Ventas.Aplicacion/Anticipos.cs:391-396`). Dinero, devolución, consumo de la autorización y bitácora en una transacción.
- Autorización reutilizada: un solo uso (`Core.Aplicacion/Transversales/Autorizaciones.cs:222`, `estado = 'aprobada'` a `usada`), con vigencia y huella que liga anticipo, importe y medio (`Anticipos.cs:421`). Una aprobada para saldo a favor no sirve para efectivo.
- Otra sucursal: se resuelve solo en la sucursal de la sesión (`Autorizaciones.cs:404`); con credenciales en la terminal del cajero, los permisos se evalúan en esa sucursal (`:582`). Un gerente de otra sucursal recibe 404 o 403.
- Caja y turno: la ruta exige `pos.cobro.registrar` y `ven.anticipo.recibir` (`Caja.Api/RutasDeReembolsos.cs:25,46-55`). Usa el turno abierto de quien atiende y el efectivo no pasa de lo esperado del turno (`Reembolsos.cs:70,191-193`). Lo reembolsado no pasa de lo cobrado por forma de pago (`:172-179`).
- Permisos relacionados: gerente y supervisor ya tienen `pos.cobro.registrar` y otros `*.autorizar`; la bandeja del frontend se abre por el sufijo (`administracion/compartido/permisos.ts:16-19`, con `core002` encendida). Nada bloquea ni abre más de lo pedido. Los roles semilla no se editan (`Core.Dominio/Rol.cs:58`).

**Avisos al dueño (no bloquean el código)**
1. **Sin tope.** La concesión va con `limite` nulo (la prueba lo confirma). Gerente y supervisor autorizan devoluciones en dinero de cualquier importe. Solo las acota el efectivo del turno o lo cobrado. D-04 no fijó límite, y `permisos.md` §5 lo deja pendiente. Igual pasa ya con `ven.devolucion.autorizar`. Si se quiere un tope, se pone en las copias del rol.
2. **En una instalación existente, D-04 no llega a nadie.** Un rol semilla nunca se asigna; se asignan copias (DEC-080; `Core.Aplicacion/CasosDeUsoDeUsuario.cs:308`). Así, la concesión al arrancar solo sirve para las copias que se hagan después. Si además la copia del administrador es anterior a SC-016, nadie puede autorizar: con `anticipos` encendida, la devolución se queda en 428. **Paso obligatorio al desplegar:** agregar `ven.anticipo.autorizar` a las copias de Administrador, Gerente y Supervisor que ya existan, antes o junto con encender la bandera.
3. Autoautorización (primera revisión, aviso 1): con el parámetro encendido, el mismo supervisor pide y autoriza devoluciones en dinero sin tope. Recomiendo dejarlo apagado mientras no haya límite.
4. Las pruebas nuevas solo recorren la devolución a saldo a favor. La devolución en dinero por POS con gerente o supervisor como autorizador no tiene prueba propia; el código que la autoriza es el mismo, con otra huella.
