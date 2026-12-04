# IT-074 — Acta de la medida de ven/0011

- **Fecha:** 2026-12-03. **Código medido:** 7b582e55 más el ajuste de la prueba de este commit. Datos ficticios.
- **Entorno:** servidor de desarrollo (4 núcleos), MySQL compartido de pruebas, base propia; Release.
- **Comando** (compilado antes con `-warnaserror`; la variable del MySQL se toma de `/tmp/claude-0/mysql-pruebas.env`):

```bash
PLATAFORMA_VOLUMEN_VEN=1 flock -o /tmp/claude-0/pruebas.lock timeout 600 dotnet test refaccionarias-platform/src/backend/Pruebas/Integracion \
  --configuration Release --no-build --filter "FullyQualifiedName~IndiceDeDocumentosPorFechaPruebas" --logger "console;verbosity=detailed"
```

- **Resultado:** 2 de 2 pasan; 200,001 documentos.

## Medianas (7 repeticiones; dos pasadas, en ms)

| Caso | Sin índice | Con índice |
|---|---|---|
| Un día, página de 100 | 314.0 / 288.8 | 7.2 / 6.3 |
| Un mes, primera página de 100 | 304.8 / 302.9 | 7.0 / 6.2 |
| Un mes, página a la mitad | 293.1 / 300.8 | 7.1 / 6.4 |
| Un mes, página de 1000 | 331.7 / 344.3 | 40.7 / 43.6 |
| Rango sin ventas | 286.7 / 282.0 | 0.5 / 0.6 |

La prueba exige mejora estricta en los casos con filas; en «rango sin ventas» solo que con índice no supere a sin índice por 5 ms o más.

## Salida completa (planes EXPLAIN ANALYZE antes y después)

La consulta del plan es la de un mes, primera página de 100, sobre `ven_documento`. «Sin» es con el índice INVISIBLE.

```text
Carga: 15 s; documentos: 200001
--- SIN el índice ---
 -> Limit: 100 row(s)  (cost=4580 rows=100) (actual time=374..374 rows=100 loops=1)
     -> Sort: ven_documento.fecha_local, ven_documento.id, limit input to 100 row(s) per chunk  (cost=4580 rows=82435) (actual time=374..374 rows=100 loops=1)
         -> Filter: ((ven_documento.empresa_id = <cache>(uuid_to_bin('00000000-0000-7000-8000-00000000f002'))) and (ven_documento.fecha_local >= DATE'2025-06-01') and (ven_documento.fecha_local <= DATE'2025-06-30'))  (cost=4580 rows=82435) (actual time=274..373 rows=8229 loops=1)
             -> Index lookup on ven_documento using uq_ven_documento_sucursal_id_folio_serie_folio_numero (sucursal_id=uuid_to_bin('00000000-0000-7000-8000-00000000f003')), with index condition: (ven_documento.sucursal_id = <cache>(uuid_to_bin('00000000-0000-7000-8000-00000000f003')))  (cost=4580 rows=82435) (actual time=0.36..358 rows=200001 loops=1)
Un día, página de 100: 100 filas, mediana 314.0 ms, peor 346.3 ms
Un mes, primera página de 100: 100 filas, mediana 304.8 ms, peor 315.5 ms
Un mes, página a la mitad: 100 filas, mediana 293.1 ms, peor 306.3 ms
Un mes, página de 1000: 1000 filas, mediana 331.7 ms, peor 349.1 ms
Rango sin ventas: 0 filas, mediana 286.7 ms, peor 292.3 ms
--- CON el índice ---
 -> Limit: 100 row(s)  (cost=3647 rows=100) (actual time=0.0911..0.126 rows=100 loops=1)
     -> Filter: ((ven_documento.sucursal_id = <cache>(uuid_to_bin('00000000-0000-7000-8000-00000000f003'))) and (ven_documento.empresa_id = <cache>(uuid_to_bin('00000000-0000-7000-8000-00000000f002'))) and (ven_documento.fecha_local >= DATE'2025-06-01') and (ven_documento.fecha_local <= DATE'2025-06-30'))  (cost=3647 rows=17542) (actual time=0.0855..0.115 rows=100 loops=1)
         -> Covering index range scan on ven_documento using ix_ven_documento_empresa_id_sucursal_id_fecha_local_id over (empresa_id = 0x0000000000007000800000000000f002 AND sucursal_id = 0x0000000000007000800000000000f003 AND '2025-06-01' <= fecha_local <= '2025-06-30')  (cost=3647 rows=17542) (actual time=0.0344..0.0516 rows=100 loops=1)
Un día, página de 100: 100 filas, mediana 7.2 ms, peor 8.0 ms
Un mes, primera página de 100: 100 filas, mediana 7.0 ms, peor 9.2 ms
Un mes, página a la mitad: 100 filas, mediana 7.1 ms, peor 7.7 ms
Un mes, página de 1000: 1000 filas, mediana 40.7 ms, peor 46.0 ms
Rango sin ventas: 0 filas, mediana 0.5 ms, peor 0.7 ms
--- SIN el índice ---
 -> Limit: 100 row(s)  (cost=4580 rows=100) (actual time=312..312 rows=100 loops=1)
     -> Sort: ven_documento.fecha_local, ven_documento.id, limit input to 100 row(s) per chunk  (cost=4580 rows=82435) (actual time=312..312 rows=100 loops=1)
         -> Filter: ((ven_documento.empresa_id = <cache>(uuid_to_bin('00000000-0000-7000-8000-00000000f002'))) and (ven_documento.fecha_local >= DATE'2025-06-01') and (ven_documento.fecha_local <= DATE'2025-06-30'))  (cost=4580 rows=82435) (actual time=213..311 rows=8229 loops=1)
             -> Index lookup on ven_documento using uq_ven_documento_sucursal_id_folio_serie_folio_numero (sucursal_id=uuid_to_bin('00000000-0000-7000-8000-00000000f003')), with index condition: (ven_documento.sucursal_id = <cache>(uuid_to_bin('00000000-0000-7000-8000-00000000f003')))  (cost=4580 rows=82435) (actual time=0.203..297 rows=200001 loops=1)
Un día, página de 100: 100 filas, mediana 288.8 ms, peor 317.4 ms
Un mes, primera página de 100: 100 filas, mediana 302.9 ms, peor 320.2 ms
Un mes, página a la mitad: 100 filas, mediana 300.8 ms, peor 333.9 ms
Un mes, página de 1000: 1000 filas, mediana 344.3 ms, peor 361.5 ms
Rango sin ventas: 0 filas, mediana 282.0 ms, peor 303.7 ms
--- CON el índice ---
 -> Limit: 100 row(s)  (cost=3643 rows=100) (actual time=0.148..0.19 rows=100 loops=1)
     -> Filter: ((ven_documento.sucursal_id = <cache>(uuid_to_bin('00000000-0000-7000-8000-00000000f003'))) and (ven_documento.empresa_id = <cache>(uuid_to_bin('00000000-0000-7000-8000-00000000f002'))) and (ven_documento.fecha_local >= DATE'2025-06-01') and (ven_documento.fecha_local <= DATE'2025-06-30'))  (cost=3643 rows=17542) (actual time=0.14..0.176 rows=100 loops=1)
         -> Covering index range scan on ven_documento using ix_ven_documento_empresa_id_sucursal_id_fecha_local_id over (empresa_id = 0x0000000000007000800000000000f002 AND sucursal_id = 0x0000000000007000800000000000f003 AND '2025-06-01' <= fecha_local <= '2025-06-30')  (cost=3643 rows=17542) (actual time=0.133..0.157 rows=100 loops=1)
Un día, página de 100: 100 filas, mediana 6.3 ms, peor 7.0 ms
Un mes, primera página de 100: 100 filas, mediana 6.2 ms, peor 7.6 ms
Un mes, página a la mitad: 100 filas, mediana 6.4 ms, peor 6.8 ms
Un mes, página de 1000: 1000 filas, mediana 43.6 ms, peor 47.6 ms
Rango sin ventas: 0 filas, mediana 0.6 ms, peor 0.8 ms
```
