# IT-268 — Segunda revisión (DEC-170: seguridad y contrato)

- **Fecha:** 2026-12-04, 10:30 p.m. Revisor en sesión distinta a la del programador. Commits 21ebeae6 y cdcc2df6 (sobre 358ef52b).
- **Veredicto: PASA.**

## Comprobaciones

1. **Filtración del certificado o su clave: PASA.** Solo `NotAfter` sale del anfitrión (`ServidorWeb.cs:46`). El `X509Certificate2` no se registra en DI. `IVigenciaDelCertificado` expone solo `VenceEn` (`Compartido/IVigenciaDelCertificado.cs:9`). El DTO lleva `venceEn`, `diasRestantes` y `semaforo` (`Respaldo.cs:52`). No hay registro en bitácora de la ruta, la contraseña, la huella ni el sujeto. Los mensajes de error de arranque no cambian.
2. **Permiso: PASA.** El campo viaja en la misma respuesta de `GET /core/respaldos/estado` (`core.respaldo.consultar`, `RutasTransversales.cs:67`). La prueba `VigenciaDelCertificadoPruebas.cs:83-100` da 403 sin permiso y 401 anónimo, y en esos cuerpos no aparecen `certificado` ni `venceEn`. Según el reporte, la mutación «ruta sin permiso» muere. En pantalla, el aviso está dentro del indicador, que no consulta sin el permiso (prueba previa del spec).
3. **Arranque (PFX o huella, Linux y Windows): PASA.** Sin certificado se registra nulo antes del `return` (`ServidorWeb.cs:34`). Con certificado se registra después de cargarlo, por el mismo camino para PFX y para huella (`:44-46`), así que no hay lectura nueva ni un fallo nuevo. `new DateTimeOffset(NotAfter)` con `Kind=Local` no lanza excepción: ni con `NotAfter` 9999-12-31 en zonas UTC+ (`ToLocalTime` lo satura en `MaxValue` y luego se resta la diferencia horaria), ni en zonas UTC−, ni con hora inexistente por horario de verano. Probado con PFX real en `:106-127`. El camino de la huella no tiene prueba en Linux, pero comparte la línea.
4. **Dependencia CORE→anfitrión: PASA.** CORE consume una interfaz de `Compartido` y el anfitrión la implementa (`ServidorWeb.cs:129`, privado). CORE no referencia al anfitrión. `AnfitrionSucursal.Construir` es el único contenedor de DI de producción y siempre llama a `ConfigurarHttps` (`AnfitrionSucursal.cs:33`), así que `ConsultarEstadoDeRespaldo` siempre se resuelve.
5. **Contrato: PASA.** Los umbrales coinciden con el plan N-04 y DEC-214: 31 días verde, 30 y 0 amarillo, −1 s rojo (`Respaldo.cs:104-110`, prueba `:44-55`). El campo es nulo sin certificado propio (`:71-80`). El tipo TS es opcional y admite nulo (`control.tipos.ts`). La pantalla no recalcula el semáforo.
6. **Exclusividad: PASA, con nota.** `Modulos/Core/LEEME.md` no figura en la lista de la ficha, pero según L63 toda ficha que reserva archivos del módulo incluye su LEEME, y ninguna otra rama abierta lo toca. Los demás archivos están en la reserva.
7. **Secretos: PASA.** La prueba genera un PFX autofirmado con contraseña aleatoria en una carpeta temporal y la borra al final.

## Sin verificar aquí

- No corrí pruebas locales: la carga del servidor era de 9.15, por encima de 8 (DEC-103 regla 9), y el encargo era de solo lectura. Me apoyo en la evidencia del programador (integración filtrada 21/21, `ng test` 138/138). La rama no tiene PR, así que aún no hay CI: debe quedar en verde en Linux y Windows antes de fusionar.
- Fuera de la reserva, para el coordinador: `instalador/LEEME.md` todavía dice «se programa aparte (IT-249)», y falta la enmienda de SPEC-CORE-002 §5.1.

Limpieza: sin procesos ni contenedores propios.
