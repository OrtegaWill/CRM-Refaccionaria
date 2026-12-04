# IT-154 — Revisión, ciclo 1 (revisor, Sonnet, por lectura, 2026-12-04)

**PASA**; fusionar exige la CI. Revisado `785fe745`: un archivo nuevo en `Pruebas/Integracion/Verificacion`, dentro de la reserva; las aserciones detectan fallas y consultas cortadas de `ven`, `com` e `inv`, y la meta de 5 minutos. Datos ficticios. No se compiló, corrió ni se repitió la medición.
Menores (`VolumenDeVerificacionPruebas.cs`): sin la variable la prueba sale en verde y no como omitida (l. 29-32); `SET GLOBAL innodb_buffer_pool_size` y `TRUNCATE performance_schema` (l. 85 y 41) afectan al MySQL compartido si se corre contra él y no se restauran; los tiempos valen con 1 GB de buffer; `..._DOCUMENTOS` solo admite múltiplos de 100,000; en `com` e `inv` no se fija cuántos registros se revisaron.
