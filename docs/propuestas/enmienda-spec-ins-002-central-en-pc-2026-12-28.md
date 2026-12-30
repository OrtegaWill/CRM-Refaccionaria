# Enmienda de SPEC-INS-002: el central en una PC con Ubuntu (lab-refax), con las decisiones de Ortega

**Estado: decisiones D-a a D-e RESUELTAS por Ortega el 2026-12-30 (DEC-351, 5); texto de la enmienda listo para su aprobación final (IT-1135, redactado por lab-refax el 2026-12-28 y actualizado el 2026-12-30).** No edita la spec ni el registro de decisiones: iría **al final** de `refaccionarias-platform/docs/08-specifications/administracion/SPEC-INS-002-instalador-central.md` como «Enmienda DEC-332/333/334/351», sin tocar el texto aprobado (DEC-289). Sin dominio, IP ni nombre de PC (DEC-126, DEC-128, DEC-332). Nada se programa hasta que Ortega apruebe esta enmienda (DEC-032). La medición de lab-refax es del 2026-12-28, de solo lectura. **Ya existe en `main`** (IT-1264 a IT-1267, IT-1335) el instalador del central con `--red local|publico`; la enmienda de modos del 2026-12-29 (DEC-342) es aparte y no se repite aquí.

## 1. Qué cambia, sección por sección

| § de la spec | Texto actual (resumido) | Texto propuesto | DEC |
|---|---|---|---|
| §1 Objetivo | «…en el VPS de producción, ya contratado y administrado por Ortega» | «…en una PC propia con Ubuntu 24.04 (`lab-refax`), administrada por Ortega». El VPS deja de ser el destino | 332 (16), 333 (21) |
| §2 «Sistema» | Solo Linux; probado en Ubuntu 22.04 | Destino Ubuntu 24.04. MySQL genérico pide `libaio1t64` y el enlace `libaio.so.1 -> libaio.so.1t64`, que el paquete no crea (ya lo dice `instalador/central/LEEME.md` «Requisitos»); `libnuma1` igual. la CI conserva Ubuntu (D-d) | 333 (21), 351 (D-d) |
| §2 «Cortafuegos» | Abre 80 y 443; SSH solo se comprueba | **Decidido (D-a): túnel saliente.** El instalador no abre el 80 ni el 443 al exterior (Caddy escucha solo en local). SSH no se cambia | 333 (22), 351 (D-a) |
| §2 «Certificado» | Let's Encrypt por ACME con el 80 abierto; alerta a 14 días | Con el túnel (D-a), el certificado público lo presenta el proveedor del túnel y el instalador necesita un modo sin ACME (ficha F-2); la alerta del certificado es un **aviso en la pantalla de administración**, con margen largo antes del vencimiento (D-e; los días exactos siguen en A-3) y solo cubre el certificado que sirve Caddy | 333 (22) |
| §2 «MySQL» | MySQL 8.4 en `127.0.0.1:3306` | Igual, pero en `lab-refax` el 3306 lo ocupa hoy el MySQL de Docker de desarrollo: en modo pruebas se usa `--mysql-puerto` (guía de IT-1136). Libres hoy: 80, 443 y 5080 | 334 (26) |
| §2.1 Respaldo, «Destino» | Una carpeta remota **ya montada** en el VPS, punto de montaje distinto del volumen de datos | Diario: **disco externo conectado a la misma PC**, montado, con la misma comprobación (punto de montaje distinto del volumen de datos: ya sirve). Semanal: **copia cifrada a un segundo disco o almacenamiento en otro lugar físico, con la clave guardada aparte** (D-b, decidido). El instalador sigue sin montar nada | 334 (28) |
| §2.1 «Purga» | Un respaldo verificado en el destino avanza `purgable_hasta`; sin ninguno, sigue en 0 | Igual. **Propuesta:** solo el respaldo diario verificado en el disco externo avanza `purgable_hasta`; la copia semanal no cuenta para purgar (es un seguro adicional, no el destino de la verificación) | 241, 334 (28) |
| §2.1 «Contenido» | Base, llaves del portal y configuración; no la clave de firma | Sin cambio. La copia semanal usa el mismo cifrado AES-256 con HMAC y la misma clave de recuperación; la clave de recuperación no se guarda en la PC ni en el destino semanal | 334 (28) |
| §6 «Seguridad» y §7 CA-3 | «hacia fuera solo 80 y 443»; CA-3: el cortafuegos admite solo 80, 443 y SSH | Con el túnel saliente (D-a): hacia fuera ninguno entrante; CA-3 pasa a «el cortafuegos admite solo SSH» y se añade que el túnel es una conexión saliente | 333 (22), 351 (D-a) |
| §7 CA-1 | En la CI, certificado de prueba y salida 4 | Sin cambio (la CI no cambia de modo). En producción con certificado de prueba sigue saliendo 4 | 289 |
| §9 A-2 «el VPS» | VPS asegurado hasta el 28-dic-2026; Ubuntu 22.04; 8 GB | **Sustituida:** `lab-refax`, PC propia con Ubuntu 24.04 y 9 GB de RAM (medido); puertos 80, 443 y 5080 libres; el 3306 ocupado por Docker de desarrollo. El VPS ya no se usa | 332 (16), 333 (21) |
| §9 A-3 | Canal de la alerta del certificado abierto | Canal decidido (D-e: pantalla de administración); **quedan abiertos los días exactos de margen** | 351 (D-e) |
| §9 (nueva) | — | **A-4, modo pruebas:** el central se instala primero en modo pruebas (nombre local ficticio y certificado de prueba; `--clave-firma ninguna`), sin detener el desarrollo en `lab-refax` (guía de IT-1136). **A-5, acceso:** los agentes preparan el paquete y el guion; Ortega instala con sus propias credenciales; ningún agente entra al central en producción (DEC-265) | 334 (26, 30) |

## 2. Decisiones (resueltas por Ortega el 2026-12-30, DEC-351, 5: «acepto tus sugerencias»)

**D-a Cómo llega internet al central: túnel saliente** (DEC-333, 22). Sin abrir los puertos 80 ni 443 al exterior; el certificado público lo presenta el túnel. Consecuencia: ficha F-2 (modo sin ACME) y CA-3 reescrito como en la tabla. Depende de un tercero; si el túnel cae, las sucursales siguen operando solas (local-first).

**D-b Copia semanal cifrada: a un segundo disco o almacenamiento en otro lugar físico, con la clave guardada aparte** (DEC-334, 28). No en la misma PC ni en el mismo domicilio que el disco diario; el proveedor, si lo hay, no se escribe en el repositorio. Consecuencia: ficha F-3 (programar la copia semanal; hoy `lib/respaldo-remoto.sh` solo escribe en una carpeta montada) y una restauración probada desde ese destino.

**D-c Del modo pruebas a producción: desinstalar con `--borrar-todo` y reinstalar limpio** (DEC-333, 21; DEC-334, 26). Certificado real, llaves y clave de firma nuevas; el modo pruebas no arrastra nada. Al declarar producción, `lab-refax` **deja de ser asiento de desarrollo** (sin fichas, sin agentes de código, sin Docker de pruebas ni compilaciones; DEC-333, 21): antes hay que mover a otra PC el MySQL de Docker de desarrollo, las compilaciones y las colas, y Ortega avisa la fecha. Consecuencia: ficha F-6.

**D-d La CI del central conserva Ubuntu** (`instalador-central.yml`, matriz `so`: `ubuntu-latest`, 22.04 y 24.04). No se retira 22.04; se evita la ficha F-4 anterior. Costo: la matriz completa sigue gastando sus minutos.

**D-e Alerta del certificado: aviso en la pantalla de administración, con margen largo antes del vencimiento.** Los días exactos quedan en A-3, abierta. Con el túnel (D-a) la renovación del certificado público es del proveedor y la alerta solo cubre el que sirve Caddy. Consecuencia: ficha F-7 (la pantalla de administración lee la vigencia y muestra el aviso; hoy solo hay journal y `registro/alertas.log`).

## 3. Qué no cambia
El modo central del mismo código; Caddy como proxy (DEC-287); las dos cuentas de MySQL (`central_app` solo datos, `central_mig` esquema); la clave de firma y su ceremonia; ningún secreto en el paquete ni en el repositorio; `purgable_hasta` solo avanza con un respaldo verificado (DEC-241); el respaldo local de la sucursal sigue al final del proyecto (DEC-309); CA-1 a CA-12 salvo CA-3 según D-a.

## 4. Fichas que harían falta después de aprobar (sin escribirlas)
- F-1: LEEME y §2 «Sistema» a Ubuntu 24.04 (texto; ya hay base en el LEEME).
- F-2: instalador del central sin ACME para el túnel (D-a), con su prueba en la CI.
- F-3: copia semanal cifrada fuera de la PC y restauración desde ella (D-b); disco externo como destino diario con prueba.
- F-5: los huecos altos del cotejo de IT-1137: una sucursal que activa una versión firmada (CA-4) y gitleaks obligatorio en la CI (CA-6).
- F-6: guía de paso a producción (D-c) y mudanza del desarrollo fuera de `lab-refax`.
- F-7: aviso del certificado en la pantalla de administración (D-e), con los días de A-3.
- (F-4, retirar Ubuntu 22.04 de la CI, **ya no hace falta**: D-d.)
