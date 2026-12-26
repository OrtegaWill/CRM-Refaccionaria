# Propuesta técnica y económica: respaldo local por sucursal (DEC-304, P2)

Fecha: 2026-12-23. Estado: **propuesta para aprobación de Ortega; no se programa antes (DEC-304).** Autor: planificador Opus (solo lectura), guardada por el coordinador refac4.
Fuentes: DEC-121, DEC-209, DEC-276, DEC-287, DEC-304; SPEC-INS-001 §2 y §2.1; SPEC-SYN-002 §8.9 y §8.10; NFR-RES-01 a 06 y NFR-PRO-03; SC-012; `docs/propuestas/diseno-restauracion-y-fusion-de-terceros-2026-12-23.md` (opción C); `refaccionarias-platform/instalador/windows/{instalar,respaldo,restaurar}.ps1`, `lib/comun.ps1`, `lib/cifrado.ps1`, `comun/descargas.txt`.
Sin datos reales del cliente. Cada cifra de tamaño, precio u horas es un **supuesto a verificar**.

## 1. Situación actual (verificada en el código)
- **Respaldo diario completo** (`windows/respaldo.ps1`; `linux/respaldo.sh` igual): Programador de tareas como SYSTEM, 02:00 por omisión (`-RespaldoHora`), `StartWhenAvailable`, límite de 6 h. Vuelca con `mysqldump --single-transaction --routines --triggers --events --set-gtid-purged=OFF`, **sin posición del binlog** (`lib/comun.ps1:382`). Incluye adjuntos, configuración, `pki` y secretos (en claro dentro del paquete cifrado). Zip cifrado AES-256-CBC + HMAC-SHA256 con la **clave de recuperación** (64 hexadecimales, se muestra una vez y no entra en el respaldo). Se verifica descifrándolo ya escrito en el destino; informa con `registrar-respaldo` (semáforo); candado compartido con el instalador.
- **Destino:** una carpeta que **debe estar en otro volumen**. Se conservan 14 días (`-RespaldoDias`) y al menos los 7 más recientes.
- **Restauración:** `restaurar.ps1` en un equipo nuevo con paquete, respaldo y clave; sube la época (§8.9, IT-618). La opción A (DEC-304) recupera del central lo posterior al respaldo.
- **MySQL:** Community 8.4.13 desde el zip oficial. El `my.ini` generado (`instalar.ps1:483`) no menciona binlog (`log-bin`, `server-id`, `binlog_expire_logs_seconds`, `sync_binlog`). En 8.4 el binlog viene encendido por omisión, en la carpeta de datos (**mismo disco**) y con caducidad de 30 días. *No verificado en un equipo real.* Con «MySQL existente» se desconoce su configuración.
- **Cuentas:** `plataforma_mig` solo tiene permisos sobre la base (sin RELOAD, REPLICATION CLIENT ni BACKUP_ADMIN).
- **Fuera de alcance escrito hoy:** SPEC-INS-001 §2 «No incluye: respaldo incremental o réplica en línea». Pérdida máxima vigente 1 día (NFR-RES-03); recuperación provisional 4 h (NFR-RES-04).
- **Copia fuera del servidor:** NFR-RES-02 pide copia cifrada diaria en otro equipo o la nube; hoy solo se cumple si el destino es un recurso de red de otro equipo. No hay copia a la nube ni rotación de discos.
- **Conciliación §8.10:** existe `ConciliacionDiaria.ConciliarDelDia`; no existe un comando para calcular totales sobre **otra** base (una restaurada).
- **Sin verificar:** tamaño real de las bases y crecimiento del binlog; que el zip traiga `mysqlbinlog.exe`; que el plugin `clone` funcione en esta instalación de Windows; equipo de las sucursales (no hay requisitos de disco, RAM ni segundo disco en el repositorio; solo «Windows 10 u 11 de 64 bits»); si alguna sucursal usará Linux; si los equipos se apagan de noche.

## 2. Requisitos propuestos
| Requisito | Hoy | Propuesto | Razón |
|---|---|---|---|
| Pérdida máxima (RPO) sin internet | 1 día | **15 min** por omisión, configurable de 5 a 60 | Las ventas de pocos minutos se recapturan con tickets impresos; con menos de 5 min hay muchos archivos y más escritura sin beneficio claro. Con internet, la opción A baja la pérdida a lo que no alcanzó a enviarse. |
| Completo | diario 02:00 | diario 02:00, con posición del binlog | Base para aplicar el binlog después. |
| Recuperación (RTO) | 4 h provisional | 4 h con equipo de reemplazo; **1 h** si solo se pierde el disco de datos y el segundo disco sigue bien | Volcado + binlog de un día en minutos para bases chicas (supuesto: menos de 5 GB); más allá conviene copia física (opción 2). |
| Retención en el segundo disco | 14 diarios | 14 diarios + binlog 14 días | Volver a cualquier minuto de las dos últimas semanas. |
| Retención externa | no existe | **30 diarios + 12 mensuales** + cierre anual | Lo que pedía NFR-RES-06 antes de SC-012; el plazo legal fiscal lo decide Ortega con el contador. |
| Prueba de restauración | trimestral a mano (NFR-RES-05) | **semanal automática** + trimestral completa en otro equipo | Ver §6. |

## 3. Opciones técnicas
**Opción 1 (recomendada). Binlog copiado y cifrado por ciclos + el volcado diario actual.** Cada N minutos: `FLUSH BINARY LOGS`, copia de los binlog cerrados, cifrado con `Cifrar-Archivo` (mismo formato) en el destino y manifiesto (archivo, posición, sha256). El volcado diario agrega `--source-data=2`. Para restaurar: volcado + `mysqlbinlog` hasta una hora o posición. Pros: reutiliza cifrado, candado, semáforo y Programador de tareas; sin dependencias nuevas; Windows y Linux iguales. Contras: pierde hasta N min; cuenta con RELOAD y REPLICATION CLIENT; el binlog crece en el disco de datos (caducidad fija). Complejidad media; riesgo bajo o medio (cadena rota sin aviso; se mitiga con manifiesto y prueba semanal).
**Opción 2. Copia física con el plugin `clone` + binlog.** MySQL Enterprise Backup es de pago; Percona XtraBackup no existe para Windows (*verificar*). Rápida en bases grandes; atada a la misma versión exacta; necesita BACKUP_ADMIN. Se adopta **solo cuando** una restauración medida supere el RTO.
**Opción 3. `mysqldump` lógico cada hora.** Simple, pero bloquea más en horario de mostrador, pierde 1 h y multiplica el volumen. No se recomienda.
**Opción 4. Réplica local (segundo `mysqld` o `mysqlbinlog --read-from-remote-server --stop-never`).** Pérdida de segundos, pero otro servicio que vigilar, y copia también los errores (borrado, ransomware): **no sustituye** al respaldo. Se pospone a V1.
**Copia externa (decide Ortega):** 4a disco USB rotado (2 o 3 por sucursal, uno siempre fuera del local; barato, sin internet, depende de una persona: «última rotación» en el semáforo); 4b recurso de red o NAS en otro local (ya lo admite el destino actual); 4c almacenamiento de objetos en la nube compatible con S3 (solo archivos ya cifrados, credencial **solo de escritura**, versionado y bloqueo de borrado; agrega una herramienta de subida con sha256 en `descargas.txt`; requiere internet y costo por GB al mes); 4d al VPS del central: **no se recomienda** (el paquete trae secretos y `pki`; DEC-276: ninguna llave ni certificado viaja al central; haría falta decisión expresa).

## 4. Estimación económica (rangos y supuestos; sin precios de proveedores)
Supuestos por verificar con la primera sucursal real: volcado comprimido 0.5 a 3 GB; binlog 0.1 a 0.5 GB por día, comprimido al 25-35 %; carpeta `archivos` 1 a 10 GB.
- **Segundo disco:** (14 × 0.5–3) + (14 × 0.03–0.18) ≈ **8 a 45 GB**; un disco de 1 TB sobra (precio por cotizar).
- **Externo** (30 + 12 + 1 completos + binlog de 30 días): ≈ **22 a 135 GB**; en la nube, GB al mes más operaciones y salida al restaurar (tarifas por cotizar). USB rotado: 2 o 3 discos de 1 a 2 TB por sucursal (por cotizar).
- **Desarrollo** (S = 2 a 6 h, M = 6 a 16 h, L = 16 a 32 h): opción 1 con USB o NAS, 6 a 8 fichas, **≈ 50 a 100 h**; subida a la nube (4c) **+ 10 a 20 h**; opción 2 más adelante **+ 16 a 32 h**; más el tiempo de la CI de Windows (cuello de botella, DEC-298).
- **Operación:** 15 a 30 min por sucursal al mes (rotación de USB y semáforo), supuesto.

## 5. Cifrado, llaves y privacidad
- Todo lo que sale del servidor va cifrado (completos y cada archivo de binlog). El binlog trae datos personales y fiscales en claro: **nunca se copia sin cifrar fuera de la carpeta de datos**.
- **Llave:** la misma clave de recuperación de la sucursal, con llave derivada por uso (HMAC con la etiqueta «plataforma-binlog-v1», como `Llave-Etiqueta`): una restauración pide una sola clave. **No viaja al central** ni entra al respaldo; la custodian dos responsables fuera del servidor (CL-12). El central solo recibe el estado del semáforo (DEC-276).
- Credencial de la nube (si 4c): DPAPI en `secretos`, solo escritura; el borrado lo hace la caducidad del proveedor.
- Cambio de clave: la nueva para respaldos nuevos; la anterior se conserva mientras existan respaldos cifrados con ella.
- Datos personales: la retención externa debe coincidir con el aviso de privacidad (`docs/borradores/taller-ola0-datos-personales.md`, *no revisado a fondo*).

## 6. Prueba de restauración automatizada
- **Cuándo:** semanal (domingo 04:00, configurable), después del completo y fuera del horario de mostrador.
- **Cómo:** `mysqld` temporal con los mismos binarios, otro puerto, `127.0.0.1` y carpeta temporal en el volumen del respaldo (`respaldo-tmp-*`); descifra el último completo, aplica el binlog hasta la última posición copiada y corre `migrar --verificar` o `verificar-datos`.
- **Qué verifica:** (a) cadena de binlog completa, sin huecos de archivo ni de posición y con sha256 igual al manifiesto; (b) **totales de conciliación §8.10** de los últimos 7 días locales cerrados, idénticos entre la base restaurada y la de producción (número e importe de ventas, cancelaciones y devoluciones; pagos por forma; movimientos por tipo; existencias por almacén), con un comando nuevo `conciliar-base` que reutilice `ConciliarDelDia` sobre otra conexión; (c) la serie de folios restaurada no queda abajo del máximo.
- **Resultado:** `registrar-respaldo --tipo prueba`; si falla, el semáforo se pone rojo. Al terminar se apaga el `mysqld` temporal por su id de proceso (nunca por patrón) y se borra la carpeta temporal sin seguir enlaces.
- **Trimestral (NFR-RES-05):** restauración completa en otro equipo con `restaurar.ps1` más binlog, a mano, con acta.

## 7. Integración al instalador (sin regenerarlo ahora)
- Entra en la **siguiente versión** por el camino normal de actualización (respaldo previo, migración, reinicio); no se rehace ningún paquete fuera de calendario.
- Parámetros nuevos (se conservan al actualizar, DEC-209): `-RespaldoIncrementalMinutos` (0 = apagado; 15 por omisión en instalación nueva), `-RespaldoExternoDestino` (USB o NAS, opcional), `-RespaldoPruebaDia`.
- `my.ini` con `Escribir-SiCambia`: `server-id`, `log-bin` explícito, `binlog_expire_logs_seconds` = retención local + margen, `sync_binlog=1`, `binlog_format=ROW`; cambiarlo reinicia MySQL en la actualización. Con «MySQL existente» solo se comprueba y avisa.
- Cuenta nueva `plataforma_respaldo` (clave en DPAPI): SELECT, LOCK TABLES, SHOW VIEW, TRIGGER, EVENT, RELOAD, REPLICATION CLIENT y BINLOG_ADMIN; BACKUP_ADMIN solo con la opción 2.
- Guiones nuevos `respaldo-incremental.ps1/.sh` y `probar-restauracion.ps1/.sh` con su tarea programada (Programador de tareas o temporizador de systemd); `restaurar.ps1/.sh -Hasta <fecha|posición>`.
- Antes de programar: enmendar SPEC-INS-001 §2 y §2.1, NFR-RES-01, 03, 04 y 06 y SPEC-SYN-002 §8.9 (la pérdida baja de «hasta un día» a «hasta N minutos») con un cambio formal (SC).

## 8. Fichas propuestas
| # | Ficha | Tamaño | Reserva probable | Frente |
|---|---|---|---|---|
| B0 | Enmienda de SPEC-INS-001, NFR-RES y §8.9 + SC | S | specs y `requisitos-no-funcionales.md` | Coordinador |
| B1 | `my.ini` con binlog, cuenta `plataforma_respaldo`, `--source-data=2` en `Volcar-Base`, parámetros y DEC-209 | M | `instalador/{windows,linux}/instalar.*`, `lib/comun.*`, pruebas `probar-*` | VPS (CI Windows) |
| B2 | `respaldo-incremental.ps1/.sh`: rotar, copiar, cifrar, manifiesto, candado, semáforo | M | guiones nuevos, `lib/cifrado.*`, `probar-respaldo-*` | VPS |
| B3 | `restaurar -Hasta`: volcado + `mysqlbinlog` + época | M | `restaurar.*`, `probar-restablecer-*` | VPS |
| B4 | Copia externa USB o NAS (segundo destino, verificación, «última rotación») | S/M | `respaldo*.ps1/.sh` | VPS |
| B4n | Subida a la nube (solo si Ortega elige 4c) | M | guion nuevo, `comun/descargas.txt` | VPS |
| B5a | Comando `conciliar-base` (reutiliza `ConciliarDelDia`) | S/M | `Anfitrion.Sucursal/Comandos/ComandosDelServidor.cs`, `Sincronizacion.Aplicacion/ConciliacionDiaria.cs` | OpenCode |
| B5b | `probar-restauracion.ps1/.sh` semanal | M | guion nuevo, pruebas | VPS |
| B6 | Semáforo: edad del último incremental, resultado de la prueba, rotación USB | S | `registrar-respaldo` y su pantalla | OpenCode |
| B7 | LEEME, guía de instalación y lista posterior a la instalación | S | `instalador/LEEME.md`, `docs/guias/*` | local |

Dependencias: B0 primero; B1 antes de B2 y B3; B5a en paralelo con B1; B5b necesita B2, B3 y B5a; B4 y B6 después de B2; B7 al final. Mutaciones para la revisión: un binlog sin cifrar en el destino; un hueco en la cadena que no falla; la prueba que pasa con totales distintos; la clave dentro de un respaldo; una conservación que borra antes de un respaldo correcto.

## 9. Decisiones que solo Ortega puede tomar
1. Presupuesto: horas de desarrollo (§4) y equipo por sucursal (segundo disco y/o 2 o 3 USB).
2. Almacenamiento externo: USB rotado, NAS en otro local o nube (proveedor y país de los datos). Confirmar que **no** se usa el VPS del central (DEC-276).
3. **Retención legal fiscal:** plazo de conservación de la información contable y fiscal (el Código Fiscal suele citarse con 5 años; *por confirmar con el contador*) y si los cierres anuales se conservan ese plazo.
4. RPO por omisión (15 min propuesto) y si se acepta el RTO de 4 h como definitivo.
5. Custodia de la clave de recuperación y de la credencial de la nube, y cómo se cambian.
6. Hacer obligatorio un segundo disco o disco externo en los requisitos de equipo de la sucursal (hoy no están escritos).

## 10. No verificado
Binlog encendido y su caducidad en equipos reales; que el zip de MySQL traiga `mysqlbinlog.exe`; que `clone` funcione en Windows con esta instalación; tamaños de las bases y del binlog; equipo y disco de las sucursales, si alguna usará Linux y si los equipos se apagan de noche; qué pasa con la época y el reenvío de eventos ya enviados tras restaurar hasta una hora (se espera idempotencia por id, ADR-011; falta prueba); precios de discos y de la nube. No se corrió ninguna prueba ni la CI.

## Aprobación (DEC-306, 2026-12-23)
Ortega aprobó las recomendaciones de esta propuesta (USB rotado, 15 minutos, segundo disco obligatorio, custodia por dos responsables, prueba semanal) y fijó la retención en **2 años** en lugar de 5. La nube (4c, B4n) no se aprobó. Pendiente de Ortega: presupuesto de equipo y horas (§4) y los responsables concretos de la custodia de la clave.

## Aplazado (DEC-309, 2026-12-23)
Ortega dejó el presupuesto, los responsables de la clave y todo lo del respaldo local para el **final del proyecto**, cuando no quede otro trabajo. Solo se concluye IT-836 (B5a), ya entregada. No lanzar B0 a B4 ni B5b a B7 antes.
