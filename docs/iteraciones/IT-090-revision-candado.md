# IT-090 — Revisión de la excepción del candado (revisor, Sonnet, 2026-12-03)

**FALLA.** Con `13035577`, si el candado 3 no conecta solo advierte: una caída de MySQL justo después de verificar el esquema, o una cadena de operar distinta de la de migrar, deja el servidor operando sin revisar comprobantes simulados. Corregir: en producción reintentar y fallar cerrado; las pruebas de arranque sin base sustituyen el candado (reserva ampliada a `Pruebas/Integracion/Core/DispositivoYConfiguracionDeArranquePruebas.cs`). **El PR 82 no se integra sin esto.**
