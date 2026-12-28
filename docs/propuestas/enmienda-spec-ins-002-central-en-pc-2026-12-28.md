# Borrador de enmienda de SPEC-INS-002: el central en una PC con Ubuntu (lab-refax)

**Estado: borrador para Ortega (IT-1135, redactado por lab-refax el 2026-12-28). No edita la spec ni el registro de decisiones.** Iría **al final** de `refaccionarias-platform/docs/08-specifications/administracion/SPEC-INS-002-instalador-central.md` como «Enmienda DEC-332/333/334», sin tocar el texto aprobado (DEC-289). Lo marcado **[DECIDE ORTEGA]** son decisiones abiertas con una recomendación; nada se presenta como resuelto. Sin dominio, IP ni nombre de PC (DEC-126, DEC-128, DEC-332). Nada se programa hasta que Ortega apruebe (DEC-032). La medición de lab-refax es del 2026-12-28, de solo lectura.

## 1. Qué cambia, sección por sección

| § de la spec | Texto actual (resumido) | Texto propuesto | DEC |
|---|---|---|---|
| §1 Objetivo | «…en el VPS de producción, ya contratado y administrado por Ortega» | «…en una PC propia con Ubuntu 24.04 (`lab-refax`), administrada por Ortega». El VPS deja de ser el destino | 332 (16), 333 (21) |
| §2 «Sistema» | Solo Linux; probado en Ubuntu 22.04 | Destino Ubuntu 24.04. MySQL genérico pide `libaio1t64` y el enlace `libaio.so.1 -> libaio.so.1t64`, que el paquete no crea (ya lo dice `instalador/central/LEEME.md` «Requisitos»); `libnuma1` igual. 22.04 queda según D-d | 333 (21) |
| §2 «Cortafuegos» | Abre 80 y 443; SSH solo se comprueba | Igual **si** llega internet por IP fija (D-a); con túnel saliente el instalador no abre el 80 ni el 443 al exterior (Caddy escucha solo en local). SSH no se cambia | 333 (22) |
| §2 «Certificado» | Let's Encrypt por ACME con el 80 abierto; alerta a 14 días | Con IP fija, igual. Con túnel, el certificado público lo presenta el proveedor del túnel y el instalador necesita un modo sin ACME (ficha F-2); la alerta de 14 días solo aplica al certificado que sirve Caddy (D-e) | 333 (22) |
| §2 «MySQL» | MySQL 8.4 en `127.0.0.1:3306` | Igual, pero en `lab-refax` el 3306 lo ocupa hoy el MySQL de Docker de desarrollo: en modo pruebas se usa `--mysql-puerto` (guía de IT-1136). Libres hoy: 80, 443 y 5080 | 334 (26) |
| §2.1 Respaldo, «Destino» | Una carpeta remota **ya montada** en el VPS, punto de montaje distinto del volumen de datos | Diario: **disco externo conectado a la misma PC**, montado, con la misma comprobación (punto de montaje distinto del volumen de datos: ya sirve). Semanal: **copia cifrada en otro lugar** (D-b). El instalador sigue sin montar nada | 334 (28) |
| §2.1 «Purga» | Un respaldo verificado en el destino avanza `purgable_hasta`; sin ninguno, sigue en 0 | Igual. **Propuesta:** solo el respaldo diario verificado en el disco externo avanza `purgable_hasta`; la copia semanal no cuenta para purgar (es un seguro adicional, no el destino de la verificación) | 241, 334 (28) |
| §2.1 «Contenido» | Base, llaves del portal y configuración; no la clave de firma | Sin cambio. La copia semanal usa el mismo cifrado AES-256 con HMAC y la misma clave de recuperación; la clave de recuperación no se guarda en la PC ni en el destino semanal | 334 (28) |
| §6 «Seguridad» y §7 CA-3 | «hacia fuera solo 80 y 443»; CA-3: el cortafuegos admite solo 80, 443 y SSH | Con IP fija, igual. Con túnel: hacia fuera ninguno entrante; CA-3 pasa a «el cortafuegos admite solo SSH» y se añade que el túnel es una conexión saliente. Depende de D-a | 333 (22) |
| §7 CA-1 | En la CI, certificado de prueba y salida 4 | Sin cambio (la CI no cambia de modo). En producción con certificado de prueba sigue saliendo 4 | 289 |
| §9 A-2 «el VPS» | VPS asegurado hasta el 28-dic-2026; Ubuntu 22.04; 8 GB | **Sustituida:** `lab-refax`, PC propia con Ubuntu 24.04 y 9 GB de RAM (medido); puertos 80, 443 y 5080 libres; el 3306 ocupado por Docker de desarrollo. El VPS ya no se usa | 332 (16), 333 (21) |
| §9 A-3 | Canal de la alerta del certificado abierto | Sigue abierta; ver D-e | — |
| §9 (nueva) | — | **A-4, modo pruebas:** el central se instala primero en modo pruebas (nombre local ficticio y certificado de prueba; `--clave-firma ninguna`), sin detener el desarrollo en `lab-refax` (guía de IT-1136). **A-5, acceso:** los agentes preparan el paquete y el guion; Ortega instala con sus propias credenciales; ningún agente entra al central en producción (DEC-265) | 334 (26, 30) |

## 2. Decisiones abiertas

**D-a [DECIDE ORTEGA] Cómo llega internet al central** (DEC-333, 22: no se abren puertos sin esta decisión).
- Opción 1, túnel saliente de un proveedor: sin puertos abiertos en el domicilio ni IP fija; el certificado público lo presenta el túnel. Cuesta una ficha del instalador (modo sin ACME) y depende de un tercero.
- Opción 2, IP fija o DNS dinámico con 80 y 443 reenviados en el router: lo que el instalador ya hace (ACME por el 80); expone la PC de producción a internet y exige IP estable.
- **Recomendación: opción 1.** Es la superficie de ataque menor para una PC que también aloja datos del cliente, y no cambia CA-1. Consecuencia: ficha F-2 (modo sin ACME) y CA-3 se reescribe como arriba. Si Ortega ya tiene IP fija y router administrable, la 2 no necesita código nuevo.

**D-b [DECIDE ORTEGA] Destino de la copia semanal cifrada** (DEC-334, 28; el proveedor no se escribe en el repositorio).
- Opción 1: almacenamiento remoto de un proveedor, con copia ya cifrada de nuestro lado. Opción 2: otro equipo propio fuera de la PC y del domicilio, por SSH. Opción 3: segundo disco externo que sale de la PC cada semana.
- **Recomendación: opción 1 u opción 2 según lo que Ortega ya tenga**; la 3 protege menos si depende de acordarse de moverlo. Consecuencia: ficha F-3 (programar la copia semanal; hoy `lib/respaldo-remoto.sh` solo escribe en una carpeta montada) y una restauración probada desde ese destino.

**D-c [DECIDE ORTEGA] De modo pruebas a producción en la misma PC** (DEC-333, 21; DEC-334, 26).
- Opción 1: `desinstalar.sh --borrar-todo --confirmo-borrar-todo` y reinstalar con certificado real, llaves y clave de firma nuevas. Opción 2: conservar base y carpeta (reinstalar sobre la misma carpeta).
- **Recomendación: opción 1.** El modo pruebas no tiene datos reales y arrastraría el certificado de prueba, llaves del portal ya vistas en pruebas y `--clave-firma ninguna`; empezar limpio cuesta minutos. Ojo: al declarar producción, `lab-refax` **deja de ser asiento de desarrollo** (sin fichas, sin agentes de código, sin Docker de pruebas ni compilaciones; DEC-333, 21). Antes hay que mover a otra PC el MySQL de Docker de desarrollo, las compilaciones y las colas, y Ortega avisa la fecha.

**D-d [DECIDE ORTEGA] ¿La CI del central deja de probar Ubuntu 22.04?** (`instalador-central.yml`, matriz `so`).
- Opción 1: conservar `ubuntu-latest` y `ubuntu-22.04`. Opción 2: dejar solo `ubuntu-latest` (hoy 24.04, el destino).
- **Recomendación: opción 2 para el central** (el destino es 24.04); el instalador de sucursal conserva su propia matriz. Del cotejo de IT-1137: ningún criterio CA-1 a CA-12 depende solo de 22.04, y se ahorra la mitad de los minutos de la matriz completa. Riesgo: un cliente futuro con 22.04 quedaría sin evidencia.

**D-e [DECIDE ORTEGA] Cómo se ve la alerta del certificado** (A-3 sigue abierta; no hay correo saliente en V1).
- Opción 1: como hoy (journal y `registro/alertas.log`). Opción 2: además un aviso en el portal para el operador.
- **Recomendación: opción 1 ahora y opción 2 cuando exista el portal de operador (SPEC-SYN-003).** Con túnel (D-a, opción 1) la renovación es del proveedor y la alerta solo cubre el certificado que sirve Caddy.

## 3. Qué no cambia
El modo central del mismo código; Caddy como proxy (DEC-287); las dos cuentas de MySQL (`central_app` solo datos, `central_mig` esquema); la clave de firma y su ceremonia; ningún secreto en el paquete ni en el repositorio; `purgable_hasta` solo avanza con un respaldo verificado (DEC-241); el respaldo local de la sucursal sigue al final del proyecto (DEC-309); CA-1 a CA-12 salvo CA-3 según D-a.

## 4. Fichas que harían falta después de aprobar (sin escribirlas)
- F-1: LEEME y §2 «Sistema» a Ubuntu 24.04 (texto; ya hay base en el LEEME).
- F-2: instalador del central sin ACME (solo si D-a = túnel), con su prueba en la CI.
- F-3: copia semanal cifrada fuera de la PC y restauración desde ella (según D-b); disco externo como destino diario con prueba.
- F-4: retirar `ubuntu-22.04` de `instalador-central.yml` (si D-d = opción 2).
- F-5: los huecos altos del cotejo de IT-1137: una sucursal que activa una versión firmada (CA-4) y gitleaks obligatorio en la CI (CA-6).
- F-6: guía de paso a producción (según D-c) y mudanza del desarrollo fuera de `lab-refax`.
