# Cotejo de CA-314-01 a CA-314-13 y M-314-1 a M-314-4 de SPEC-SYN-001 contra las pruebas (IT-1184)

Acta interna de lectura (no es aceptación de Ortega). Hecha por lab-refax el 2026-12-28 sobre `main` (`db18e61db` y posteriores sin cambios en estos archivos). No se corrió ninguna prueba: se leyeron las aserciones. **Cubierto** = hay una aserción concreta sobre el resultado de la tabla de la spec; **Parcial** = se prueba solo una parte o por una vía distinta; **Sin prueba** = ninguna. Rutas de pruebas relativas a `refaccionarias-platform/src/backend/Pruebas/Integracion/`. Sin IP, dominios, huellas reales ni rutas con nombre de usuario (AC-1184-3).

**Dónde corren.** Las pruebas de `Sincronizacion/` y `Core/` son de integración .NET con MySQL en contenedor: corren en Linux en la CI (trabajo «Servidor: integración (sincronizacion …)») y en Windows solo al marcar el PR «listo» (DEC-109). Los guiones del instalador de CA-314-07: el de Windows corre en `windows-latest` (`.github/workflows/instalador.yml:266-273`); **el de Mac no lo ejecuta ningún flujo** (`grep` en `.github` sin resultados).

**Aviso de rotulado.** Dos pruebas llevan un rótulo `CA_314_nn` que no coincide con la tabla de la spec: `ActivacionDeEquipoPruebas.cs:256` («CA_314_07», pero prueba `GET /syn/equipo`, no el guion de otra cuenta) y `ActivacionDeEquipoPruebas.cs:293,317` («CA_314_08», pero prueban bitácora y evento de la activación, no autorizar de nuevo). No es un hueco, pero un `grep CA_314_07` engaña. Y `EmergenciaConHuellaPruebas.cs:21` («CA_314_05») prueba la emergencia en el central, que la spec deja para la fase 3; el CA-314-05 de la tabla lo prueba `HuellaEnElCanalPruebas.cs:101`.

## 1. Matriz de criterios

| CA | Resultado esperado | Prueba y aserción que lo demuestra | Veredicto |
|---|---|---|---|
| 01 Mismo código dos veces a la vez | Un solo equipo autorizado | `Sincronizacion/ActivacionDeEquipoConcurrentePruebas.cs:15` (`CA_314_01_dos_conexiones…`): `:32` exactamente un 201; `:34-35` la perdedora 422 `syn.activacion.no_valida`; `:37-38` un equipo activo y un código usado; `:40` un intento más | **Cubierto** |
| 02 Código vencido, usado, anulado o equivocado | Mismo 422 `syn.activacion.no_valida` | `ActivacionDeEquipoPruebas.cs:77`: `:104-106` los cuatro cuerpos son iguales salvo la correlación; `:108` una sola huella en la base | **Cubierto** (el estado 422 de cada uno se verifica antes de `:104`; confirmar al lanzar una ficha si se quiere el código en cada caso) |
| 03 Sin certificado o certificado no registrado | 403 con su `motivo` | `Sincronizacion/HuellaEnElCanalPruebas.cs:43`: sin certificado 403 sin motivo, certificado ajeno 403 `no-reconocida`, el registrado pasa (`AssertNoAutorizado`, `AssertPasa`); `ActivacionDeEquipoPruebas.cs:112` para la activación | **Cubierto** |
| 04 Huella en encabezado o cuerpo | Se ignora | `HuellaEnElCanalPruebas.cs:77` (cinco vías: `X-Huella`, `X-Dispositivo` con la huella en mayúsculas y minúsculas, cuerpo, `X-Client-Cert`; todas 403, y con el certificado real pasa); `ActivacionDeEquipoPruebas.cs:49`; `Core/SesionConHuellaPruebas.cs:120` | **Cubierto** |
| 05 Equipo con huella que solo manda `X-Dispositivo` | 403 | `HuellaEnElCanalPruebas.cs:101`: por su id 403 `no-reconocida` (con y sin el montaje de certificados), por la prueba de posesión con la clave que conserva 403 y una sesión `rechazada` con motivo `dispositivo_posesion_no_valida` (`:119`), y el desafío también 403 | **Cubierto** |
| 06 Suspender o revocar con sesión abierta | 403 en la petición siguiente; al revocar, sesión cerrada en `core_sesion` | 403 `suspendida` y `revocada` con la sesión abierta: `HuellaEnElCanalPruebas.cs:125` (por SQL directo: la sesión sigue `activa`, última aserción). **Cierre de la sesión al revocar:** `Sincronizacion/RevocarCierraSesionesPruebas.cs:42` (`:75` cero sesiones activas, `:76` una `cerrada` con motivo `pc_revocada` y tokens borrados, `:79-80` 403 `revocada` y `:83-85` la renovación falla; `:88-89` las de otras PC siguen), `:95` (si el cierre falla no se revoca), `:119` (por la orden `revocarPc` del central), `:144` (suspender no cierra y da 403 `suspendida`) | **Cubierto** |
| 07 Guion abierto con otra cuenta de Windows | Se detiene antes de usar el código | Windows: `instalador/pruebas/probar-autorizar-equipo-windows.ps1:72-81` (otra cuenta y proceso elevado: sale con el código de cuenta, `Llamadas.Count -eq 0`, ningún certificado nuevo en `CurrentUser`); corre en la CI de Windows. Mac: `probar-autorizar-equipo-mac.sh:93` («con sudo sale con 2 sin crear nada»), **sin ejecutor en la CI** | **Parcial**: Windows cubierto; Mac con prueba pero sin correr nunca en CI; la «otra cuenta» de Mac no tiene caso propio (solo root/sudo) |
| 08 Autorizar de nuevo un equipo revocado | Mismo id, caja e historial; la huella anterior ya no entra | `Sincronizacion/AutorizarDeNuevoPruebas.cs:93`: `:116` 201 con el mismo `dispositivoId`; `:117` mismo número de PC; `:120` ninguna PC con la huella A; `:122-123` dos códigos usados y ninguno pendiente; `:125` la huella A da `no-reconocida` y `:127` la B entra. Unitaria: `Unitarias/Sincronizacion/AutorizarDeNuevoDispositivoPruebas.cs:46` (huella nueva, no la anterior) | **Cubierto** (la caja y el historial se comparan en `:118`, aserción de varias líneas; verificar al lanzar si cubre la caja) |
| 09 Descargar dos veces el certificado de un móvil | La segunda falla | `Sincronizacion/ActivacionDeMovilPruebas.cs:109` (`:128-132` la primera 200 con `application/x-pkcs12`, `no-store` y 3DES; `:133` la segunda 404 `no_existe`; `:134` una ficha inventada también), `:151` (seis descargas a la vez: una 200 y cinco 404, `:160-161`), `:165` (vale antes de 5 minutos, a los 5 da 404, `:176-178`) | **Cubierto** (fase 2) |
| 10 Certificado de un equipo de otra sucursal | 403 `no-reconocida` | `HuellaEnElCanalPruebas.cs:154`: segunda sucursal real con su propia base; `:167` el equipo ajeno está activo allá; el certificado ajeno da `no-reconocida` y el propio pasa | **Cubierto** |
| 11 Equipo con el método anterior | Sigue entrando (desafío, firma, `X-Dispositivo`) | `HuellaEnElCanalPruebas.cs:175` (canal y desafío 200), `Core/SesionConHuellaPruebas.cs:193` (abre y renueva con desafío y firma; sin firma 403) | **Cubierto** |
| 12 Certificado del servidor con menos de 60 días | Se renueva solo, sin reiniciar, y los equipos siguen entrando | `Core/RenovacionDelCertificadoPruebas.cs:295`: la conexión nueva entrega el certificado B sin reiniciar (`:323`, antes de 10 s), el estado publica su fecha (`:30` del cuerpo), la conexión viva y la nueva siguen en 200. **Lo que «se renueva solo a menos de 60 días»** vive en `instalador/linux/renovar-certificado.sh:4` y se ejercita en `instalador/pruebas/probar-linux.sh:339` (caso de fallo) | **Parcial**: el cambio de archivo sin reiniciar y la entrada de los equipos, cubiertos; no consta una aserción de que el umbral de 60 días dispare la renovación (confirmar en `probar-linux.sh`/`probar-windows.ps1:418` antes de afirmar más) |
| 13 Archivo del certificado nuevo dañado | Sigue el anterior y queda registrado | `RenovacionDelCertificadoPruebas.cs:337` (dañado y con otra contraseña: no reemplaza al vigente, advertencia en el registro, `:349,357`) y `:375` (uno válido que vence antes no se adopta) | **Cubierto** |

## 2. Mutaciones (¿consta que mueren?)

| Mutación | La mata (spec) | Evidencia en las fichas | Veredicto |
|---|---|---|---|
| M-314-1 No comparar la huella | CA-03 y CA-10 | `docs/iteraciones/IT-842.md:115`: M1 en GitHub (corrida 51575992790) mata CA_314_03, CA_314_10 e IT_842_8, «por aserción» | Consta que muere |
| M-314-2 No mirar el estado en cada petición | CA-06 | `IT-842.md:115`: M2 (corrida 51576000672) mata CA_314_06; y `IT-846.md:83-84` (M1 revocar sin cierre, M2 tragarse el fallo) para el cierre | Consta que muere |
| M-314-3 Aceptar la huella de un encabezado o del cuerpo | CA-04 | `IT-842.md:115` (M3, corrida 51576008682), `IT-843.md:79` (M1 muere en `CA_314_04`) e `IT-844.md:93` (en CI, por aserción) | Consta que muere |
| M-314-4 No invalidar la huella anterior al autorizar de nuevo | CA-08 | `IT-845.md:119` (M1 `Huella ??= huella.Bytes`: mueren CA-314-08, IT845_2 y el candado) e `IT-841.md:75,90` (unitarias, en CI) | Consta que muere |

Nota: son reportes de las fichas, no una repetición de hoy. Las pruebas del CA-08 se reescribieron después en IT-845 (`IT-845.md:146`); la mutación se corrió sobre esa versión (`IT-845.md:132`, base verde 51731572458).

## 3. Teléfonos y tabletas (§6.5, §8, §9)

| Exigencia | Prueba | Veredicto |
|---|---|---|
| §5/§6: activar un móvil por código y descargar una sola vez (iPhone/iPad por perfil, Android por `.p12` 3DES) | Android: `ActivacionDeMovilPruebas.cs:109,151,165` (`.p12` 3DES, `:132`). iPhone/iPad: `:182` (`El_perfil_de_iOS…`: tipo `application/x-apple-aspen-config`, nombre `equipo.mobileconfig`, XML, sin la contraseña en el texto y con la carga `com.apple.security.pkcs12`). La descarga única del perfil de iOS (segunda vez 404) no se prueba con ese tipo: las pruebas de una sola vez usan Android | **Parcial** |
| §9: la llave y el certificado del móvil viven solo en memoria hasta su descarga; nunca en disco, base ni registro | `:197` (la contraseña no aparece en el texto), `:246-265` (un proveedor de registro captura todo y ningún secreto sale), `:278` («guarda el archivo o su contraseña»: cero filas en las tablas revisadas). No cubre el sistema de archivos del servidor | **Parcial**: base y registro, sí; disco, no |
| §9: contraseña de al menos 12 caracteres y alfabeto sin ambiguos | `:120-121` (longitud ≥ 12 y alfabeto `A-HJ-NP-Za-km-np-z2-9`) | **Cubierto** |
| §6.5 y §8 «borrar datos, reiniciar, cambiar IP, sucursal sin internet, otra cuenta» por columna | No hay prueba por columna de la tabla de §8 para iPhone, iPad y Android; el «otra cuenta de Windows» es CA-07 (guion de PC); los demás comportamientos son del dispositivo real («por probar en fase 0») | **Sin prueba automática** (propio de la fase 0 a mano, no de la CI) |
| Revocar un móvil | `ActivacionDeMovilPruebas.cs:488` forma parte de la prueba de la reversa de la migración `syn/0029` (conserva el móvil revocado); **no hay una prueba de revocar un móvil por la ruta de administración con aserción propia** que se haya verificado aquí | **Sin prueba verificada** (confirmar con `AdministracionDePcPruebas`) |

## 4. Huecos por gravedad y fichas propuestas (sin escribir)

**Media**
1. **CA-07 Mac sin ejecutor.** El guion `probar-autorizar-equipo-mac.sh` no lo corre ningún flujo; solo probaría root/sudo, no «otra cuenta». *Ficha de una línea:* ejecutar el guion de Mac en un trabajo `macos` del flujo `instalador.yml` (o declararlo manual en el acta) y añadir el caso «otra cuenta»; archivo: `instalador/pruebas/probar-autorizar-equipo-mac.sh` y `.github/workflows/instalador.yml`.
2. **CA-12, el umbral de 60 días.** No consta aserción de que a menos de 60 días se renueve y a más no. *Ficha:* probar `renovar-certificado.sh` con certificados de 59 y 61 días; archivo: `instalador/pruebas/probar-linux.sh` (y el equivalente de Windows).
3. **Móvil, descarga única del perfil de iOS.** La segunda descarga 404 y la de 5 minutos se prueban con Android; el perfil de iOS solo en `:182`. *Ficha:* repetir `:109` y `:165` con `plataforma = "ios"` en `Sincronizacion/ActivacionDeMovilPruebas.cs`. Y revisar si revocar un móvil tiene prueba propia (arriba).

**Baja**
4. **§9 «solo en memoria».** No se revisa el disco del servidor durante la activación. *Ficha:* aserción de que el directorio temporal no recibe archivos con la clave durante la activación (mismo archivo).
5. **Rótulos que engañan** (aviso de arriba): renombrar `CA_314_07`/`CA_314_08` en `ActivacionDeEquipoPruebas.cs:256,293,317` y el `CA_314_05` de `Central/EmergenciaConHuellaPruebas.cs:21` a su verdadero criterio (cambio de nombres, sin cambiar aserciones).
6. **CA-02 y CA-08**: confirmar que cada tipo de código inválido verifica el 422 individualmente y que la caja se compara (`AutorizarDeNuevoPruebas.cs:118-119` compara estado, nombre, tipo, protección y huella; no una asignación a caja ni el historial: tratarlo como **Parcial** si la spec los exige).

**Sin hueco alto.** Ningún criterio de la tabla queda sin prueba; los de fase 1 de seguridad (01 a 06, 08, 10, 11 y 13) están cubiertos con aserciones sobre el resultado y sus cuatro mutaciones constan como muertas.

## 5. En curso, sin cotejar
PR 881 (IT-1051, un solo código vigente) y PR 768 (IT-861 B, enclave) siguen abiertos; IT-1173 (descarga en el registro de acceso) es ficha en `main`: su hueco no aparece en este cotejo.

## Cómo se hizo
Lectura de la tabla de aceptación de SPEC-SYN-001 (líneas 265-290), `grep` de `CA_314_`/`CA-314-`/`M-314-` en `Pruebas/` y de `M-314` en `docs/iteraciones/`, y lectura de las aserciones de cada prueba citada. Los números de línea son de `main` al 2026-12-28.
