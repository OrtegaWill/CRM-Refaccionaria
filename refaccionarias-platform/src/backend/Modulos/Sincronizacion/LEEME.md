# SYN (sincronización y dispositivos) — resumen

SPEC-SYN-001 y SPEC-SYN-002 §13. Servidor: `Sincronizacion.Api`, `.Aplicacion`, `.Dominio`, `.Contratos`, `.Infraestructura` (EF, solo dispositivos). La central NO se programa todavía.

## Rutas (`/api/v1/syn`)
`GET|POST /dispositivos`, `GET /dispositivos/{id}`, `POST /dispositivos/{id}/codigo|suspender|reactivar|revocar` (permiso `syn.dispositivo.administrar`); `POST /activacion` y `POST /desafios` (sin sesión, con límite; ver «Límites»); `GET /estado`.

## Contratos
Ofrece `IEventos` (la bandeja de salida) y el verificador de dispositivo. `IEventos.PublicarAsync` NO devuelve la secuencia: ningún módulo la usa.

## Tablas (`database/migrations/syn`, 0001 a 0009)
`syn_tipo_dispositivo[_modulo]`, `syn_dispositivo`, `syn_codigo_activacion`, `syn_intento_activacion`, `syn_desafio`, `syn_bandeja_contador` (una fila por sucursal), `syn_bandeja_salida` (`secuencia`, `operacion_id`, `estado`, `enviado_en`).

## Bandeja de salida (`BandejaDeSalida.cs`)
- `PublicarAsync` valida y acumula en memoria; el evento se escribe AL FINAL, antes de confirmar, con todos los de la operación juntos y el mismo `operacion_id`. Operación revertida: ningún evento ni hueco en la secuencia.
- `operacion_id` sale de `IGeneradorIdentificador` (no de `Guid.CreateVersion7()`), el mismo en toda la transacción.
- Se reserva con un `UPDATE` del contador de la sucursal (nunca `MAX(secuencia)`: la purga lo haría retroceder). Es el ÚLTIMO bloqueo de toda operación (SPEC-SYN-002 §13.1).
- Purga: solo lo ya enviado, contado desde `enviado_en` (DEC-139, sustituye a DEC-096); sin central no se purga.
- Reintento: `Compartido/Datos/ReintentoDeOperacion` repite la operación completa ante 1213 y 1205 (también envueltos por EF), tope 3, solo con clave de idempotencia; un 409 reintentable nunca se guarda bajo la clave.

## Límites (DEC-094, DEC-212)
- Cifra única: 5 en 15 minutos y 15 de espera (`ReglasDeActivacion`, `EsperaPorIntentos`).
- Activación: fallos por origen y por código (resumen). Respuesta: el 422 uniforme. Se purgan los de más de 30 minutos (ventana más espera) en cada intento.
- Desafíos: por origen cuentan los emitidos sin contestar con firma válida (`syn_desafio.origen`, que queda nulo al contestarse). Respuesta: 429, nunca 403 (la aplicación cerraría la sesión). Además, 20 vivos por PC.
- El origen es `Connection.RemoteIpAddress`: si algún día hay un proxy delante, todas las PC compartirían cupo.

## Orden de bloqueos
Activación y desafíos toman, ANTES de la transacción, candados con nombre (`GET_LOCK`, `CandadoPorClave`) y los sueltan después de confirmar (IT-157): activación, primero origen y después código; desafíos, origen. Con la lectura confirmada, un bloqueo dentro de la transacción no bastaba sin una fila por origen.
Existencias y costo (INV), crédito, folio y, por último, el contador de la bandeja. Una operación que toma el contador antes que el folio se interbloquea (reproducido el 2026-12-02).

## Trampas
- Las pruebas de bloqueos usan `SET SESSION innodb_lock_wait_timeout`, nunca `SET GLOBAL` (MySQL compartido), y la secuencia/`MAX` se prueba purgando la más alta.
- `Pruebas/Integracion/Sincronizacion/ModuloDeMostradorDePrueba.cs` es un módulo solo de pruebas que imita a VEN; sus datos son ficticios.
- Los cuerpos de INV y TER se completaron sin subir la versión del evento (aún no hay sucursal en producción); después de la primera instalación real, todo cambio sube de versión.

## Puerto de PC para otros módulos (IT-059, DEC-164)
`ConsultaDeDispositivos` también implementa `IDispositivoDeLaSucursal` (CORE): verdadero solo si la PC existe, está activa y es de la empresa y la sucursal pedidas. Lo usa POS al asignar PC a una caja.
