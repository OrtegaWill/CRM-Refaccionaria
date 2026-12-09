# Propuesta: instalador productivo con catálogos SAT precargados y opción «¿cargar datos DEMO?»

Fecha: 2026-12-09. Autor: coordinador. Estado: **propuesta para decisión de Ortega**. No se programa nada hasta que apruebe y se enmiende SPEC-DEMO-001 y SPEC-INS-001 (regla dura 1).

## 1. Lo que pide Ortega
1. Cada instalador productivo crea su base de datos con los catálogos del SAT ya cargados.
2. Durante la instalación pregunta: «¿Desea incorporar los datos DEMO?». Si responde SÍ, en ese momento se cargan los datos DEMO en la base recién instalada.

## 2. Punto de partida (verificado en el repositorio)
- **Catálogos SAT.** Ya viajan en todo paquete (`instalador/catalogos/catalogos-sat.zip`, 17 catálogos, ~151,001 filas, huella SHA-256 en `ORIGEN.md`) y `linux/instalar.sh` ejecuta `cargar-catalogos-fiscales` tras migrar (línea ~713). Si la carga falla, hoy solo emite un **AVISO** y la instalación sigue: la base puede quedar sin catálogos. Windows (`instalar.ps1`) hace lo equivalente.
- **Datos DEMO.** Hoy son otro instalador (`instalador/demo/instalar-demo.sh|ps1`) que envuelve al real y llama `--restaurar-base demo.sql.gz` en una base **nueva**. Se niega si la base o instalación no es DEMO (SPEC-DEMO-001 R6 y §7.2). El volcado trae su propia organización, empresa, sucursal «DEMO Matriz», usuarios, folios y series.
- **IT-471 (en curso):** el generador de la demo ya meterá los catálogos SAT dentro del volcado.

## 3. Propuesta
### 3.1 Catálogos SAT: garantizados, no «mejor esfuerzo»
- Tras migrar, el instalador carga el ZIP y **verifica** (17 catálogos, conteo de filas, huella). Si falla: la instalación **se detiene** con mensaje claro y puede repetirse (idempotente). Sin catálogos no se emite el «instalación correcta».
- La verificación queda como paso visible en el resumen final («Catálogos SAT: 17 / 151,001 filas»).
- Sin cambio de producto: solo el instalador (Linux y Windows) y sus pruebas.

### 3.2 Pregunta de datos DEMO (recomendación: opción A)
**Momento.** Después de migrar y cargar catálogos, **antes** de `primera-configuracion`. En ese instante la base no tiene organización ni datos de operación.

| Respuesta | Qué ocurre |
|---|---|
| NO (por omisión) | Flujo normal: primera configuración (organización, empresa, sucursal, administrador). |
| SÍ | Se restaura el volcado DEMO (ya con catálogos SAT, IT-471) sobre esa base vacía, se corre `verificar-datos`, se omite `primera-configuracion` (la DEMO trae su organización), se emite la tabla de usuarios y contraseñas temporales y el código de la PC, con el aviso «DEMO, no usar en operación». |

**Instalación desatendida:** banderas `--con-demo` / `--sin-demo`; sin ninguna, en modo no interactivo = **sin demo**.

**Por qué no «mezclar» en una base ya configurada.** El volcado DEMO trae su propia organización, empresa, sucursal, series de folios y usuarios; mezclarlo con datos reales rompe BR-CORE-001/002 (empresa y sucursal de la sesión), folios únicos y la bitácora. Por eso el SÍ solo se ofrece sobre base **sin organización**. Para pasar de producción a DEMO (o al revés) se reinstala; nunca se mezcla.

### 3.3 Dónde viaja el volcado DEMO (decisión de Ortega)
- **A (recomendada): complemento aparte.** El paquete productivo no lleva datos DEMO (~60 MB menos); el SÍ busca `complemento-demo-<versión>.tar.gz|zip` junto al instalador o pide la ruta; verifica `HUELLA`, `sha256Volcado` y `huellaMigraciones` igual que hoy. Pro: producción limpia, ningún dato ficticio en un equipo real por descuido. Con: dos archivos.
- **B: todo en uno.** El paquete lleva la carpeta `demo/`. Pro: un solo archivo, la pregunta siempre funciona. Con: más tamaño y datos ficticios presentes en cada equipo productivo.

### 3.4 Protecciones (siguen siendo obligatorias)
1. NO por omisión; para SÍ interactivo se exige escribir la palabra `DEMO`.
2. Se niega si la base ya tiene organización o datos de operación, o si existe una instalación no DEMO en el equipo/puerto (se conserva §7.2).
3. Una base cargada con DEMO queda **marcada** (parámetro de instalación `modo=demo`, nombres «DEMO…»): no puede activarse contra el central ni sincronizar, ni recibir «primera configuración»; la interfaz y el resumen lo dicen.
4. Registro sin secretos; contraseñas solo por pantalla, una vez (como hoy).
5. Un instalador DEMO separado puede seguir existiendo (para presentaciones) y reutilizar el mismo camino interno; no se duplica la lógica.

## 4. Trabajo y orden (en iteraciones; sin horas inventadas)
| # | Iteración | Qué | Depende de |
|---|---|---|---|
| 0 | IT-471 (en curso) | Catálogos SAT dentro del volcado DEMO | — |
| 1 | Documentos | Enmienda de SPEC-DEMO-001 (§6.5, §7.1, §7.2, R6) y SPEC-INS-001; DEC | Aprobación de Ortega |
| 2 | Linux | Verificación estricta de catálogos; pregunta/banderas; restaurar DEMO; marca `modo=demo` | 0, 1 |
| 3 | Windows | Igual en `instalar.ps1` (equivalencia con Linux) | 2 |
| 4 | Pruebas | CP: NO, SÍ, SÍ sobre base con datos (rechazo), desatendido, catálogos faltantes, repetir instalación; mutaciones de la protección | 2, 3 |
| 5 | Empaquetado | Complemento DEMO (opción A) o carpeta `demo/` (opción B); regenerar paquetes | 2, 3 |
Las iteraciones 2 y 3 comparten archivos de instalador: **un solo programador a la vez** (regla de exclusividad), 4 puede ir en paralelo con 3 si sus archivos son de pruebas.

## 5. Riesgos
- **Demo en producción por error:** mitigado con NO por omisión, palabra DEMO, rechazo con datos y marca irreversible.
- **Volcado DEMO viejo contra migraciones nuevas:** se conserva la comprobación `huellaMigraciones`; sin coincidencia se rechaza.
- **Tiempo de instalación:** restaurar ~60 MB comprimidos añade minutos; solo con SÍ.
- **Windows sin prueba local:** la equivalencia completa la corre la CI al marcar el PR listo (DEC-109).

## 6. Decisiones que necesito de Ortega
1. ¿Aprueba el flujo (pregunta antes de la primera configuración; SÍ solo sobre base sin organización; no se mezcla con datos reales)?
2. ¿Complemento aparte (A) o todo en uno (B)?
3. ¿La instalación se detiene si los catálogos SAT no cargan (recomendado) o sigue con aviso como hoy?
4. ¿Una base con DEMO puede convertirse después en productiva? Recomendación: **no**, solo reinstalando.
