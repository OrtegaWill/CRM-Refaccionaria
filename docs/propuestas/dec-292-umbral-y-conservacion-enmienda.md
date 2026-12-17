# Enmienda propuesta: valor inicial del umbral de precios y conservación del historial de accesos (DEC-292)

Estado: **PROPUESTA del planeador, SIN APROBAR.** No se programa nada de aquí hasta que se apruebe (regla dura 1, DEC-032).
- Parte A (umbral 15 %): la aprueba Ortega. Como no es borrado ni acción irreversible, también cabe en la delegación DEC-265 si el coordinador la registra «por delegación».
- Parte B (purga a 12 meses): **solo Ortega**. DEC-265 excluye expresamente los «borrados o acciones irreversibles».
Fichas que dependen de esta enmienda: IT-722 (A) e IT-723 (B).

Lectura sobre `main` (524c2d0fa), solo lectura. Lo que encontré:
- **Umbral.** `syn.version.confirmar_si_cambian_pct` se siembra en `database/migrations/syn/0024_version_en_espera.sql` como definición de CORE (`core_parametro_definicion`): decimal de 0 a 100, solo de nivel `sucursal`, con `valor_por_omision = ''`. No hay ningún `core_parametro_valor` sembrado. La constante está en `Core.Contratos/CambioDePreciosDeVersion.cs:28`.
- **Captura.** Hoy ya se puede capturar: la pantalla `administracion/parametros` llama a `PUT /core/parametros/{codigo}` con `nivel: "sucursal"` y el permiso `core.parametro.editar`. `versiones-en-espera.ts:79` muestra «Umbral sin capturar…» cuando `umbralPct` es nulo.
- **Instaladores.** Ni el de sucursal (`instalador/linux/instalar.sh`, `windows/`) ni `primera-configuracion` (`Core.Aplicacion/PrimeraConfiguracion.cs`) capturan el umbral. El comando dice que «no inventa ningún dato del negocio» (SPEC-INS-001 §4).
- **Lo que dicen las especificaciones.** SPEC-SYN-002 §8.5 y SPEC-SYN-003 §8.8 y N3: «Nace sin valor… Dato pendiente (solo Ortega): el valor del umbral». DEC-292 fija el 15 % «como valor inicial recomendado», pero también dice que «mientras una sucursal no lo capture sigue valiendo sin valor». Con solo DEC-292 no queda definido *dónde* nace el 15 %: eso es lo que resuelve la parte A.
- **Historial de accesos de PCs.** Son tres tablas:
  - central: `core_acceso_de_sucursal` (core/0028, IT-690);
  - central: `syn_pc_rechazo_recibido` (syn/0027, IT-695);
  - sucursal: `syn_pc_rechazo`, agregada por hora y con `publicado_en`.
  Las dos del central son de **solo inserción**: `TablasDeCore.cs:51` y `TablasDeSincronizacion.cs:40` las declaran sin `Borrar`, y `Pruebas/Arquitectura/InmutabilidadDeMovimientosPruebas.cs` (l.40, 42, 68-103) falla si alguien les declara `Borrar` o escribe `DELETE`.
- **Historial de un usuario (A3).** Es `core_sesion` en la sucursal (core/0002). Se declara `Leer|Insertar|Actualizar` (`TablasDeCore.cs:39`), sin `Borrar`.
- **Contradicción en el expediente.** `05-data-model/modelo-fisico.md` §8 dice «`core_sesion`: purga de sesiones cerradas a los 90 días», pero SPEC-CORE-001 §5.1 (A3, DEC-226) dice «no se purga ningún acceso hasta decidir el plazo». No hay código que purgue `core_sesion`.
- **Mecanismo de tareas.** Ya existe y se reutiliza: `ITareasProgramadas` (`core_tarea_ejecucion`, SPEC-CORE-002 §8, con aviso de tarea fallida CP-CORE-56) más un `BackgroundService` diario. Hay tres precedentes:
  - `TareaDePurgaDeAvisos` y `PurgarAvisos`: por lotes de 500, cada lote en su transacción y un solo archivo que borra;
  - `PurgaPeriodicaDeIdempotencia`;
  - `PurgaPeriodicaDeBandeja` (DEC-139: la única excepción de borrado sobre una tabla protegida, vigilada por una prueba de arquitectura).

## A. Valor inicial del umbral (SPEC-SYN-002 §8.5; SPEC-SYN-003 §8.8 y N3; SPEC-INS-001 §4)

**A1 (recomendada).** El 15 % nace solo en las sucursales **nuevas**, como valor de nivel sucursal que crea `primera-configuracion`:
- Si el comando **crea la sucursal en esa misma ejecución**, escribe `core_parametro_valor` (nivel `sucursal`, valor `15`) con su bitácora `alta`, con el mismo origen del resto del comando, dentro de su única transacción.
- Opción nueva del comando: `--umbral-precios-pct <0..100|ninguno>`. Sin la opción vale 15 (DEC-292). Con `ninguno` no escribe valor: queda «sin capturar», como hoy.
- El 15 vive en una constante junto al código del parámetro (`Core.Contratos/CambioDePreciosDeVersion.cs`), con referencia a DEC-292.
- La definición sigue con `valor_por_omision = ''`. Así, las sucursales que **ya existen** siguen «sin valor: se aplica como hoy, con aviso», tal como dice DEC-292, hasta que su administrador lo capture en Parámetros. Ninguna migración cambia el comportamiento de una sucursal instalada.
- Repetir `primera-configuracion`, actualizar o restaurar no crea ni cambia el valor: la sucursal ya existe.
- El instalador de sucursal **no cambia** en esta enmienda: hereda el 15 a través del comando. Exponer `--umbral-precios-pct` en `instalar.sh` y en el de Windows queda como D-A2 para después.

Texto que sustituye en SPEC-SYN-002 §8.5, en la viñeta «El parámetro es dato de la sucursal…»:
> «Nace con **15 %** en cada sucursal nueva: lo escribe `primera-configuracion` como valor de la sucursal (DEC-292), salvo `--umbral-precios-pct ninguno`. Una sucursal instalada antes, o creada con `ninguno`, queda sin valor; sin valor, se aplica sin pedir confirmación y la pantalla de estado muestra «umbral sin capturar». El administrador lo cambia en Parámetros. Las pruebas usan un valor marcado «de prueba». Sigue pendiente (solo Ortega): si además se mide por magnitud de una baja (DEC-284).»

En SPEC-SYN-003, §8.8 y N3: «Dato pendiente: el valor del umbral» pasa a «Valor inicial 15 % en sucursales nuevas (DEC-292); se mide por proporción».

En SPEC-INS-001 §4 (comando `primera-configuracion`) se agrega la opción `--umbral-precios-pct`, con la excepción declarada a «no inventa datos»: el valor lo fijó el dueño en DEC-292.

**A2 (alternativa, no recomendada).** Cambiar `valor_por_omision` a `15` con una migración nueva de SYN. Se descarta porque activa el umbral de golpe en **todas** las sucursales ya instaladas, sin que nadie lo capture, y eso contradice el texto de DEC-292.

**A3 (alternativa mínima).** No sembrar nada. Solo el aviso de `versiones-en-espera.ts` y la descripción del parámetro dirían «recomendado: 15 %». Cumple DEC-292 al pie de la letra, pero no deja ningún valor inicial.

Dudas (recomendación):
- D-A1. ¿El valor inicial se registra en la bitácora como `alta` con el origen del comando, que es anónimo? Sí, igual que la sucursal y la empresa que crea el mismo comando.
- D-A2. ¿Se expone `--umbral-precios-pct` en los instaladores de sucursal (Linux y Windows)? Después, en una ficha aparte. Mientras tanto, el valor se cambia en Parámetros.
- D-A3. ¿El aviso de las sucursales ya instaladas sugiere el 15 %? Sí, con texto, en una ficha simple de pantalla aparte: «Umbral sin capturar… Valor recomendado: 15 %».

## B. Conservación de 12 meses del historial de accesos (SPEC-CORE-001 §5.1 A3; enmienda de administración de PCs, «Retención» y O3; `modelo-fisico.md` §6 y §8)

**B1. Regla.**
- El historial de accesos se conserva **12 meses calendario**: el corte es `ahora − 12 meses`, en UTC.
- Lo anterior al corte se borra con una tarea programada diaria y sin intervención.
- El plazo es una **constante del código con referencia a DEC-292**, no un parámetro editable. Un parámetro permitiría que alguien con `core.parametro.editar` borrara rastros con un solo cambio (pasarlo a 1 día). Para cambiar el plazo hace falta otra decisión y otra versión.

**B2. Qué se purga.** Una tarea por módulo dueño; ninguna lee ni borra tablas de otro módulo.

| Tabla (módulo, lado) | Fila purgable | Tarea |
|---|---|---|
| `core_acceso_de_sucursal` (CORE, central) | `ocurrio < corte` | `core.accesos.purgar` |
| `core_sesion` (CORE, sucursal; A3) | `creado_en < corte` **y** (`estado <> 'activa'` **o** `renovacion_vence_en < corte`). Nunca una sesión cuya renovación siga vigente | `core.accesos.purgar` |
| `syn_pc_rechazo_recibido` (SYN, central) | `ultima < corte` | `syn.rechazos_pc.purgar` |
| `syn_pc_rechazo` (SYN, sucursal) | `hora < corte` **y** `publicado_en IS NOT NULL`. Lo no publicado no se borra, igual que con la bandeja (DEC-139) | `syn.rechazos_pc.purgar` |

**B3. Mecánica.**
- Igual que `PurgarAvisos`: lotes de 500 por `id`, cada lote en su transacción. Una tabla con falla no detiene a las demás; al final la falla se propaga para que `core_tarea_ejecucion` la registre como fallida (CP-CORE-56).
- El resumen de la ejecución da cuántas filas borró por tabla. No se escribe bitácora por fila.
- Se apoya en un índice nuevo, `(ocurrio, id)`, sobre `core_acceso_de_sucursal` (migración core nueva). En `core_sesion` el programador comprueba el plan con `EXPLAIN` y agrega el índice en la misma migración solo si hace falta.

**B4. Lo que cambia en la protección de solo inserción.** Este es el cambio de diseño que se aprueba aquí.
- `core_acceso_de_sucursal` y `syn_pc_rechazo_recibido` siguen **sin `Actualizar`**, pero se declaran con `Borrar`.
- La prueba de arquitectura cambia de «sin `Borrar`» a lo siguiente:
  - `DELETE` solo desde un archivo nombrado por tabla, el de la purga;
  - solo con la condición de corte;
  - nunca `UPDATE`, `TRUNCATE` ni `REPLACE`.
  Es el mismo patrón de excepción que `syn_bandeja_salida` (DEC-139).
- `core_sesion` gana `Borrar` con la misma vigilancia: un solo archivo.

**B5. Texto que se sustituye.**
- SPEC-CORE-001 §5.1, «Conservación»: «Se conserva 12 meses (DEC-292). Lo anterior lo borra la tarea diaria `core.accesos.purgar`; nunca una sesión con renovación vigente. El respaldo sigue teniendo lo purgado hasta que su propia retención lo descarte.»
- Enmienda de administración de PCs, «Retención»: «12 meses (DEC-292), con `core.accesos.purgar` y `syn.rechazos_pc.purgar`.»
- `modelo-fisico.md`:
  - §8, fila `core_sesion`: «Purga a los 12 meses (DEC-292, sustituye a los 90 días)»;
  - filas nuevas: `core_acceso_de_sucursal` y `syn_pc_rechazo*`, «12 meses»;
  - §6: las dos tablas pasan de «solo inserción» a «solo inserción salvo la purga de conservación».

Dudas (recomendación):
- D-B1. ¿Entra `core_sesion` (el historial de un usuario, A3)? Sí: DEC-292 cita A3. Si Ortega quiere limitarla a las PCs, IT-723 quita la fila de `core_sesion` y no se corrige `modelo-fisico.md` §8.
- D-B2. ¿Hace falta avisar antes de la primera purga? No: con producción reciente no hay filas de más de 12 meses. La primera corrida en el cliente de validación no borra nada hasta un año después de su instalación.
- D-B3. ¿Se exporta lo purgado antes de borrarlo? No en esta enmienda: el respaldo ya lo conserva. Si hace falta para auditoría, se pide aparte.
