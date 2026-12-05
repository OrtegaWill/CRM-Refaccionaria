# IT-292 — Revisión (permisos y aislamiento, DEC-170; cubre la acotada)

- **Revisado:** 40106c2e, e19da437, 332bc857 contra `origin/main`. Ciclo 1 de 2. 2026-12-05.
- **Veredicto: NO VERIFICADO.** La lectura no encuentra bloqueantes ni menores; las pruebas y mutaciones no se pudieron correr en local (ver abajo). Pasa a PASA con la CI en verde sobre 332bc857.

## Comprobaciones (lectura)
1. **Reserva:** PASA. Los 9 archivos están en Core, sus contratos y sus pruebas, más la ampliación H-1 (`Catalogos.cs`, `ParametrosYCatalogosPruebas.cs`).
2. **K12 con DEC-212:** PASA. `Core.Aplicacion/Transversales/ArchivosVinculados.cs:15-16,28`: `empresa_id = @e` va siempre; sucursal se omite solo si la entidad se declara `Empresa`; la no declarada cuenta como de sucursal. Es la misma regla de `Archivos.cs:231,292` (IT-287). Sin texto del cliente concatenado (el fragmento es constante; `entidad` va como parámetro).
3. **Enum:** PASA. `Core.Contratos/Transversales.cs:83-87`: `Sucursal = 0`, `Empresa = 1`. Ningún uso numérico ni persistido (Catalogo, Terceros y las pruebas usan el nombre).
4. **Pruebas K12:** PASA (lectura). `ArchivosVinculadosPruebas.cs:123-154`: archivo de otra empresa con la sucursal propia (mata quitar el filtro de empresa) y entidad de sucursal y sin declarar (mata tratar toda entidad como de empresa). Literales propios; `pruebat-ficha` declarada `Empresa` en `ModuloTransversalesPrueba.cs:132-134`.
5. **H-1:** PASA (lectura). `Catalogos.cs:309-311` cuenta solo la empresa de la sesión, o todas si la moneda es de la plataforma; ya no revela si otra empresa usa la clave. Prueba `ParametrosYCatalogosPruebas.cs:206-224` (otra empresa con XTS propia en uso; esperado 200).
6. K12 sin consumidor de producción hoy (solo pruebas): el cambio no amplía lo que ve nadie en producción. Sin secretos ni datos reales. Fronteras: sin cambios.

## No verificado
- Integración filtrada y la mutación de H-1 (`id = @e` → `1 = 1`): la corrida no arrancó (la ruta tomó el SDK 8 en lugar de `/opt/dotnet` 10) y no quedó tiempo para repetirla. Las mutaciones de K12 solo constan en el reporte del programador. Las cubre la CI.

Limpieza: sin procesos ni contenedores propios (copia `/tmp/claude-0/rev-IT292` borrada).
