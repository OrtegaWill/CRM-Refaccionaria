# IT-246 — Segunda revisión de seguridad (DEC-170)

- **Fecha:** 2026-12-04. **Rama:** `iter/IT-246-syn-limites` (ef96d430). Solo lectura del diff, sin compilar ni correr pruebas.
- **Veredicto: PASA** (con dos observaciones que no bloquean).

## Comprobado

1. **Exclusividad:** los 22 archivos están en la reserva (SYN, `migrations/syn/0009`, sus pruebas y cuentas, SPEC-SYN-001, catálogo de API solo en líneas de SYN, ficha). PASA.
2. **Origen falsificable:** se toma de `Connection.RemoteIpAddress` (`RutasDeActivacion.cs`, `OrigenDe`); no hay `ForwardedHeaders` ni lectura de `X-Forwarded-For` en el servidor. Un cliente no puede elegir su origen por cabecera. PASA.
3. **Concurrencia:** desafíos y activación toman `GET_LOCK` antes de la transacción y lo sueltan después de confirmar (`CandadoPorClave`, `Repositorios.cs`); activación en orden fijo origen → código, sin ciclo posible entre orígenes distintos. Pruebas de 20 peticiones simultáneas para N-06 y N-07. PASA.
4. **Liberar el cupo sin la clave:** `DarPorContestadoAsync` solo se llama tras `ConsumirAsync` y `VerificarFirma` correctos (`CasosDeUsoDeActivacion.cs`, `VerificadorDePosesion`); hay prueba con firma de otra clave. PASA.
5. **PC legítima:** en el inicio de sesión la posesión se verifica antes que la contraseña y el rechazo se confirma (`Resultado.Correcto`), así que una contraseña mal escrita no consume cupo (hay prueba). Las peticiones ya limitadas no crean filas: la espera no se alarga sola. PASA.
6. **Purga:** la espera cuenta `[último − 15, último]` con `ahora − último < 15`, así que toda fila que cuenta tiene `ocurrido_en > ahora − 30`; el `DELETE … < ahora − 30` no la alcanza, ni siquiera si corre desde otro origen a la vez. Los desafíos conservan `origen` mientras no se borren (vencidos de más de un día): más que los 30 minutos que cuentan. Prueba de frontera incluida. PASA.

## Decisiones del programador frente a DEC-212

- **Contar solo desafíos sin contestar:** correcto. N-06 pide «la cifra de la activación», y la activación cuenta fallos, no emisiones; contar emisiones bloquearía a una PC tras 5 inicios o renovaciones, que es justo el daño que N-06 quería evitar. Queda escrito en SPEC-SYN-001 §7. Que lo confirme el coordinador como lectura de N-06.
- **429:** correcto. DEC-094 («misma respuesta») rige la activación, no los desafíos; un 403 cerraría la sesión en la pantalla.
- **Cupo compartido tras un proxy:** riesgo aceptable y bien declarado; como solo cuentan los no contestados, las PC sanas detrás del mismo proxy casi no lo consumen.
- **30 minutos de purga:** es el mínimo que no borra nada que cuente (punto 6). Correcto.

## Observaciones (no bloquean; para cola)

- O-1. **Agotar conexiones:** `/syn/desafios` es sin sesión y ahora cada petición espera hasta 10 s el `GET_LOCK` con una conexión del pool (`Repositorios.cs`, `SegundosDeEsperaDelCandado`). Una ráfaga desde un solo origen puede ocupar el pool unos segundos para todas las PC. Ya pasaba en la activación. Sugerencia: espera corta (0 a 1 s) en el ámbito `syn.desafio` y responder 429 de inmediato.
- O-2. **Desafíos que nunca se contestan sin culpa de la PC:** una renovación con token vencido se rechaza antes de verificar la posesión (`Core.Aplicacion/CasosDeUsoDeSesion.cs`, `RenovarAsync`, primer `return Rechazo`), y varias pestañas que renuevan a la vez pueden sumar fallos. Riesgo bajo; vigilar en la demo.
- Rotar direcciones (IPv6 o varias IP en la red local) sigue sirviendo para probar códigos al azar: el límite por código no lo cubre por diseño (DEC-112). No es de esta iteración.

Limpieza: sin procesos ni contenedores propios (no se levantó nada).
