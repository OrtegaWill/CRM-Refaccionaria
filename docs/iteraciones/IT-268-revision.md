# IT-268 — Revisión acotada (ciclo 1 de 2)

**Veredicto: FALLA, solo por exclusividad.** En el código, por lectura, no hay bloqueantes. Revisados `21ebeae6` y `cdcc2df6` (HEAD). Sin compilar ni probar (por encargo).

## Bloqueante

1. **Reserva:** `refaccionarias-platform/src/backend/Modulos/Core/LEEME.md:20-23` está fuera de la reserva (`docs/iteraciones/IT-268.md`, «Archivos reservados»). CLAUDE.md, regla de exclusividad 5 y 9. Que el reporte lo declare no amplía la reserva.
   - **Valoración:** el texto es correcto y lo piden DEC-151 y L63; la omisión es de la ficha (L63: los LEEME del módulo van en la reserva desde la ficha). No se vio otra rama abierta (IT-267, IT-269 a IT-271) que lo toque.
   - **Salida:** el coordinador amplía la reserva en la ficha; no hace falta cambio del programador ni nueva lectura del código. Con la ampliación registrada, el veredicto pasa a PASA sobre `cdcc2df6`.

## Comprobado por lectura

- Resto de archivos: dentro de la reserva.
- Umbral (`Respaldo.cs`, `EstadoDelCertificado`): rojo vencido, amarillo con 30 días o menos (DEC-214), verde en otro caso; el semáforo del respaldo no cambia.
- Contrato: `certificado { venceEn, diasRestantes, semaforo }` o nulo; servidor y `control.tipos.ts` coinciden.
- Permiso: viaja en la misma ruta; la prueba cubre 403 y 401 sin el dato. Sin secretos en la respuesta: solo la fecha.
- Fecha: sale del certificado que se entrega a Kestrel (`ServidorWeb.cs`); nulo sin certificado. CORE no lee archivos.
- Pruebas: literales propios; bordes 31 d, 30 d + 1 s, 30 d, 0 y -1 s; pantalla en amarillo, rojo, verde, nulo y sin campo, con teclado y axe.
- **Redondeo de `diasRestantes`: aceptado.** Hacia arriba mientras vale y hacia abajo ya vencido; concuerda con el semáforo (amarillo equivale a 0..30, rojo a negativo) y está probado. El plan no lo fijaba y la pantalla no lo usa; debe quedar escrito en la enmienda propuesta en la ficha.

## Pendientes del coordinador (no son del programador)

- SPEC-CORE-002 §5.1: enmienda propuesta en la ficha.
- `EXP/04-architecture/catalogo-api.md:109` no lista `certificado` (Definition of Done 11); la ficha no lo reservaba ni lo menciona como pendiente.
- `refaccionarias-platform/instalador/LEEME.md:130` aún dice que el aviso «se programa aparte».

## No verificado

- Compilación, formato, pruebas, mutaciones (las tres de la ficha solo las declara el programador) y CI en Linux y Windows. Nada se fusiona sin CI en verde.
- Camino por huella del almacén de Windows: sin prueba propia.
- Va encadenada sobre IT-252.

Limpieza: sin procesos ni contenedores propios.
