# Hallazgos 2026-12-05: sesiones, contraseñas, bloqueo, terminales (SYN) y firma del lado del servidor

Auditoría defensiva solo por lectura de `main` (`c8702452`), sin compilar ni ejecutar. Contra SPEC-CORE-001, SPEC-CORE-002,
SPEC-SYN-001, PS-01 a PS-08 y DEC-085, DEC-088, DEC-094, DEC-102, DEC-112, DEC-113 y DEC-212. No repite `docs/hallazgos/`.

## Resultado

**Sin defectos demostrables en el alcance.** No se encontró ninguna desviación de la especificación aprobada que se pueda
mostrar con archivo y línea y un escenario concreto. Abajo, lo que se revisó y por qué pasa, para no repetirlo.

## Revisado sin defecto demostrable

Las rutas son relativas a `refaccionarias-platform/src/backend/`.

- **Inicio de sesión (SPEC-CORE-001 §6.1; PS-05):** orden terminal, credenciales, estado, temporal vencida, sucursal activa y
  asignación (`Modulos/Core/Core.Aplicacion/CasosDeUsoDeSesion.cs:95-160`). La respuesta pública es la misma para todo rechazo que
  no sea de terminal (`:135`, `:159`). Se gasta una derivación aunque la cuenta no exista (`:119-121`). Durante un bloqueo temporal
  no se cuentan fallos y una contraseña correcta también se rechaza (`:126`, `:184-189`).
- **Contador de fallos en concurrencia:** la cuenta se lee con `FOR UPDATE` (`Modulos/Core/Core.Infraestructura/Repositorios/Repositorios.cs:142-149`, `:186-191`).
  Los intentos simultáneos no pierden fallos.
- **Política de bloqueo (DEC-085, DEC-113):** 5 fallos dan 15 minutos y el tercer bloqueo del día exige al administrador
  (`Modulos/Core/Core.Dominio/Usuario.cs:259-290`). Un acierto reinicia el contador (`:302-312`). Desbloquear libera los dos
  bloqueos (`:159-170`). El bloqueo queda en el historial (`Core.Aplicacion/PoliticaDeAcceso.cs:37-58`) y en la bitácora de `Usuario`
  (`Core.Infraestructura/Datos/ReglasDeBitacoraDeCore.cs:17`).
- **Pantalla de desbloqueo y cambio de contraseña (DEC-088 b, FR-CORE-005):** los fallos cuentan para el bloqueo
  (`CasosDeUsoDeSesion.cs:468-490`; `CasosDeUsoDeUsuario.cs:583-591`). La regla «repetida» se mira después de verificar la actual
  (`:593`). Cambiar la contraseña cierra las otras sesiones (`:605-608`) y restablecerla las cierra todas (`:669`).
- **Validación por petición (PS-01, PS-02, PS-06):** la sesión, la vigencia, el usuario activo, la sucursal activa, la misma
  organización y la temporal vigente (`CasosDeUsoDeSesion.cs:225-242`). Los tokens se guardan solo como resumen y se comparan por
  resumen (`Core.Dominio/TokenOpaco.cs`).
- **Renovación (PS-07, DEC-085):** exige prueba de posesión. Si el token ya rotó o viene de otra PC, la sesión se cierra
  (`CasosDeUsoDeSesion.cs:318-337`). El tope de 10 horas no se mueve (`Core.Dominio/Sesion.cs:142-146`). Los choques de versión
  responden como sesión no válida (`CasosDeUsoDeSesion.cs:288-295`).
- **Contraseñas (PS-08, BR-CORE-010):** PBKDF2-SHA256 con sal propia, 600 000 iteraciones, comparación en tiempo constante y tope
  de iteraciones al leer (`Core.Dominio/DerivacionDeContrasena.cs`).
- **Canal (PS-03, BR-SYN-001, BR-SYN-003):** la PC debe estar activa, ser la de la sesión y estar en la sucursal de la sesión
  (`Anfitrion.Sucursal/Canal/CanalDePeticionesMiddleware.cs:77-96`). La actividad se anota solo después de comprobarlo (`:100-103`).
  La terminal de desarrollo se rechaza al arrancar en producción (`Anfitrion.Sucursal/Arranque/VerificadorDeDispositivoAlArrancar.cs:38`).
  El identificador de una PC real no basta para abrir sesión
  (`Modulos/Sincronizacion/Sincronizacion.Infraestructura/VerificadorDeDispositivo.cs`, `BastaParaAbrirSesion => false`).
- **Activación (PS-04, BR-SYN-002, DEC-094, DEC-212 N-07):** código de un solo uso y vigente. La PC debe estar pendiente y la
  sucursal debe aceptar operaciones (`Sincronizacion.Aplicacion/CasosDeUsoDeActivacion.cs:120-165`). Hay espera por origen y por
  código, con candados de MySQL (`:84-108`). El origen se toma de `RemoteIpAddress` y no de un encabezado
  (`Sincronizacion.Api/RutasDeActivacion.cs:85`). La fila del código se lee con `FOR UPDATE` (`Infraestructura/Repositorios/Repositorios.cs:117-120`).
- **Desafío y posesión (ADR-016, DEC-212 N-06):** el desafío se consume con un `UPDATE` atómico, ligado a la PC y vigente, antes de
  mirar la firma (`Repositorios.cs:145-152`; `CasosDeUsoDeActivacion.cs:244-251`). Firma ECDSA P-256/SHA-256 en formato P1363 de
  64 bytes exactos; un error de forma es un rechazo (`Sincronizacion.Dominio/ClavePublica.cs:89-131`). Una PC no activa no recibe
  desafío y no cuenta (`CasosDeUsoDeActivacion.cs:198-201`).
- **Alta, suspensión y revocación (SPEC-SYN-001 §7, DEC-091, DEC-094):** acotadas a la empresa y la sucursal de la sesión. La PC
  propia no se suspende ni se revoca. La versión se comprueba y la revocación es definitiva
  (`Sincronizacion.Aplicacion/CasosDeUsoDeDispositivos.cs:165-236`; `Sincronizacion.Dominio/Dispositivo.cs:98-115`).

## Observaciones que no son defecto contra la especificación (para decisión, no se corrigen aquí)

1. **El código de una PC pendiente revocada no se anula** (`CasosDeUsoDeDispositivos.cs:228-236`). DEC-112 dice que revocar
   «invalida su código». Hoy no sirve porque la activación exige una PC pendiente (`CasosDeUsoDeActivacion.cs:135`), pero
   `syn_codigo_activacion` lo sigue mostrando sin usar. Si se quiere que el dato refleje la regla: anular los códigos vigentes en
   `RevocarDispositivo` y probarlo con una consulta del código después de revocar.
2. **DEC-085 (3)** dice que el acceso «se invalida antes al cerrar el turno», y **FR-CORE-006** pide el «cierre remoto de sesiones
   por un administrador». Ninguna especificación aprobada (SPEC-CORE-001 §5, SPEC-POS) define una ruta o una regla para eso, así que
   no se programa sin especificación (regla dura 1). Lo decide el coordinador.
3. **Firma de actualizaciones o respaldos del lado del servidor:** ni SPEC-CORE-002 ni SPEC-SYN-001 a 004 piden firmar paquetes de
   actualización ni respaldos. En el servidor no hay código de ese tipo; la única firma es el desafío de ADR-016. No se audita lo que
   no está especificado. Los defectos del respaldo están en `2026-12-05-instalador.md`.

## Límites

Solo lectura. No se compiló ni se corrieron pruebas. El frontend (almacén de la clave en IndexedDB) y el instalador quedaron fuera.
