# IT-208 — Revisión (ciclo 1 de 2, solo lectura)

**Veredicto: PASA** por lectura. HEAD revisado: `26b7eef8`.

Rutas relativas a `refaccionarias-platform/src/frontend`; `app/` es `aplicacion/src/app/`.

## Comprobado
- Reserva: los cambios propios (`93498309^..HEAD`) están todos en la reserva de la ficha.
- Compatibilidad: la interfaz no la calcula; usa el estado del servidor, que sale de la tabla de aplicaciones (`FichaDeParte.cs:195-201` en main, con empresa de la sesión).
- Alternativa: con vehículo se pide su ficha antes de juntarla; si falla no se agrega; «sinAplicacion» pide confirmación (A1). Misma ruta de AUT.
- El vehículo no se pega a la venta: no está en `peticionDeCalculo` ni en `peticionDeVenta`; `limpiar` lo borra; conversión y venta en espera no lo llevan; en espera pide aviso (V2). V1 y V4: no hay quitar a mano ni copia al documento.
- Contrato contra main: `contextoDeBusqueda {tipo,id,texto}`; en PUT, ausente no cambia. Sin palabras del giro en el código de ventas del diff.
- Cada resultado usa el vehículo de la consulta que lo mostró.
- Hay pruebas escritas para los criterios 1 a 5 de AUT y la interfaz de VEN §14.7.

## Bloqueantes
Ninguno.

## Menores
1. `app/automotriz/ficha-parte.ts:383-395`: la persona se lee en `pase-a-cotizacion.ts:48`, después de esperar la ficha de la alternativa; si cambiara la sesión durante esa espera, la parte entraría a la entrada de la otra persona.
2. `app/ventas/venta-mostrador.ts:906`: si la entrada se conserva (recuperar, convertir o corregir), salir de pantallas que preguntan ofrece «Salir y descartar» aunque la entrada no se descarta. La ficha ya declara el caso de inventarios.
3. La prueba de «vehículo de la consulta anterior» cubre la búsqueda de mostrador; no vi una equivalente para partes por vehículo.

## No verificado
- Pruebas, lint, build y mutaciones: no corridos (encargo de solo lectura). Lo reportado en la ficha no lo reproduje.
- CI: la rama no tiene pull request. No se fusiona sin Windows y Linux en verde.
- Rama 44 commits detrás de main (incluye IT-201): no vi archivos propios en común; falta actualizar y correr contra el servidor real. Revisión visual a 1280 px pendiente.

Limpieza: sin procesos ni contenedores propios.
