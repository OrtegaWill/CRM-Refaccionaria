# IT-212 — Revisión acotada (ciclo 1 de 2)

**Veredicto: PASA** (HEAD `b995fb7f`). Revisión de solo lectura, sin compilar ni correr pruebas.

- **Reserva:** 3 archivos (middleware, `ActividadDePcPruebas.cs`, ficha); todos reservados.
- **SY-3:** cumplido en `CanalDePeticionesMiddleware.cs:91-102`: la actividad se anota después de validar la sesión y de comparar PC y sucursal; se quitó de `VerificarDispositivoAsync`. Sin otro llamador de `IActividadDeDispositivos`.
- **Pruebas:** sin token y token inválido (401, sin actividad), sesión de otra PC (403, ninguna de las dos PC) y sesión propia sin permiso (403, sí anota). Con límite de tiempo y datos ficticios. El intervalo de 5 minutos y la PC suspendida siguen cubiertos en `PosesionYCanalPruebas.cs:410-450`.
- **Mutación (leída, no ejecutada):** volver a anotar antes de validar rompe los 3 casos negativos; anotar entre los pasos 2 y 3 rompe el de la otra PC. El programador la reporta muerta (3 de 4).
- **Seguridad:** el rechazo no cambia; la actualización sigue limitada a la PC activa; sin secretos ni datos reales.

## Bloqueantes

Ninguno.

## Menores

- `Modulos/Core/Core.Contratos/Dispositivos.cs:96-97`: el comentario dice «una terminal activa hizo una petición»; falta precisar «con sesión válida de esa terminal» (fuera de la reserva).
- `ActividadDePcPruebas.cs:64`: el caso sin permiso comprueba el 403, no el código de error.

## No verificado

- Compilación, formato y pruebas: valen las cifras del reporte del programador; no hay CI (sin push ni PR).
- `AdministracionDePcPruebas` no terminó en local: la CI debe pasarla en verde antes de fusionar.
- Rama 84 commits detrás de `origin/main`; main no tocó los archivos de este cambio. Falta actualizarla y la CI.
- Segunda revisión de seguridad con Opus (DEC-170): pendiente.

Limpieza: sin procesos ni contenedores propios.
