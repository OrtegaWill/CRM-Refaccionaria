# IT-246 — Revisión acotada (ciclo 1 de 2)

**Veredicto: PASA**, sobre `ef96d430`. Revisión estática por encargo (sin compilar ni correr pruebas). Falta la CI en verde en Linux y Windows antes de fusionar.

## Comprobado

- **Reserva:** los 22 archivos del cambio están en la reserva. En `catalogo-api.md` solo cambia lo de SYN (ruta, 429, `tipo` y código).
- **Migración:** `syn/0009` es el siguiente número (main llega a 0008; ningún otro worktree usa 0009). Solo agrega columnas anulables, índices y una restricción. Su huella `613a4dbd66f0` coincide con `CuentasDeSincronizacion`. El mapeo EF coincide por lectura.
- **Cuentas de base de datos:** única ampliación, `DELETE` en `syn_intento_activacion`, que usa la purga. `syn_desafio` ya tenía `UPDATE`.
- **N-06:** 5 en 15 minutos y 15 de espera, con candado por origen. Solo la firma válida quita el origen. El inicio de sesión confirma la transacción también al rechazar credenciales (`CasosDeUsoDeSesion.cs`), así que el desafío contestado deja de contar.
- **N-07:** conteo por origen y por resumen del código, candados siempre en el orden origen y código, misma 422. La purga a 30 minutos no borra nada que aún sostenga una espera.
- **Secretos y SQL:** sentencias parametrizadas; del código solo se guarda el resumen.

## Mutaciones (razonadas sobre las pruebas, no ejecutadas por el revisor)

- Quitar el límite por origen: la mata `DEC_212_N06_un_origen_con_cinco_desafios...` (sexto 429).
- Contar solo por IP: la mata `DEC_212_N07_cinco_fallos_con_el_mismo_codigo...` (el sexto origen daría 201).
- No purgar: la mata `DEC_212_N07_los_intentos_de_mas_de_30_minutos...` (conteo final 1). También mata purgar a los 15 minutos.

El programador reporta las tres ejecutadas y muertas.

## Bloqueantes

Ninguno.

## Menores

1. `LimitesPorOrigenYCodigoPruebas.cs`, prueba `DEC_212_N06_los_desafios_contestados..._aunque_la_contrasena_falle`: solo hace 4 inicios fallidos, así que pasaría aunque esos 4 contaran. La parte «aunque la contraseña falle» no queda demostrada; bastan 5 o más fallos antes de pedir el último desafío.
2. `docs/05-data-model/catalogo-tablas.md:51` y `diccionario-datos.md:855` no reflejan `syn/0009` (columnas nuevas e intentos por código con purga). Están fuera de la reserva: dejar en cola.
3. Los puntos 1 a 4 de «Para confirmar por el coordinador» de la ficha siguen abiertos (el mensaje del 429 en pantalla queda pendiente).

## No verificado

Compilación, formato, arquitectura, unitarias e integración (solo consta el reporte del programador); CI y Windows.

Limpieza: sin procesos ni contenedores propios.
