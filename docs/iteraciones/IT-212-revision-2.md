# IT-212 — Segunda revisión de seguridad (DEC-170)

**Veredicto: PASA.** Solo lectura, sin compilar; base `39553396`, commits `7e127d62` y `b995fb7f`.

| Comprobación | Resultado |
|---|---|
| Exclusividad | PASA. Tres archivos: el middleware, `Pruebas/Integracion/Sincronizacion/ActividadDePcPruebas.cs` (nuevo) y la ficha. |
| Anotación sin sesión válida | PASA. `CanalDePeticionesMiddleware.cs:99-102` queda después del 401 (l. 84-87); el único otro llamador de `IActividadDeDispositivos` era `VerificarDispositivoAsync` y se quitó (l. 150-155). No hay más llamadores en el código. |
| Anotación con sesión de otra PC o de otra sucursal | PASA. La anotación va después del 403 del paso 3 (l. 92-95) y usa `dispositivo.DispositivoId`, ya igual a `sesion.DispositivoId`. |
| PC suspendida o revocada | PASA. Sin cambio: rechazo en el paso 1 y, además, el `UPDATE` filtra `estado = 'activa'` (`Repositorios.cs:100`). |
| Caminos legítimos que dejan de anotar | Solo los que el hallazgo SY-3 pide quitar: el identificador de la PC sin sesión o con sesión inválida o ajena. Las rutas `.SinSesion()` (activación, desafío, inicio y renovación de sesión) ya no anotaban antes. Los rechazos de los pasos 4 a 7 siguen anotando, con sesión válida de esa PC. |
| Qué depende del dato | Solo se muestra: `Respuestas.cs:16,27` y la pantalla `administracion/pcs/pcs.ts:149-152`. Ninguna regla, bloqueo ni posesión lo lee; la bitácora lo excluye (`ReglasDeBitacoraDeSincronizacion.cs:16`). |
| Cambios en la autenticación | Ninguno: mismo orden de pasos, mismos códigos y mismos errores; solo cambia el momento de la escritura. Un fallo de `RegistrarAsync` ahora ocurre tras validar la sesión; antes ocurría tras verificar la PC (mismo efecto, 500). |
| Pruebas | Los 4 casos (sin token, token inválido, sesión de otra PC sin anotar ninguna de las dos, y con sesión propia que sí anota aunque falte el permiso) verifican el criterio y matan la mutación de la ficha. Llevan `Timeout`. No los corrí (encargo sin compilar). |

**Observaciones (no bloquean):**
1. `Core.Contratos/Dispositivos.cs:96-97` sigue diciendo «una terminal activa hizo una petición»; conviene «con sesión válida de esa terminal». Está fuera de la reserva: queda para el coordinador.
2. `AdministracionDePcPruebas` no terminó en local; necesita la CI en verde antes de fusionar.

Limpieza: sin procesos ni contenedores propios (no levanté nada).
