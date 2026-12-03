// Lo que comparten todos los recorridos (IT-052): comprobaciones, cálculo en centavos y la limpieza de lo observado en el navegador.
export { sql } from './entorno-real.mjs';

export const resultados = [];
export const comprueba = (nombre, ok, detalle = '') => {
  resultados.push({ nombre, ok: Boolean(ok), detalle });
};
export const igual = (nombre, real, esperado) =>
  comprueba(nombre, String(real) === String(esperado), `real=${real} esperado=${esperado}`);
export const hay = (texto, trozo) => texto.includes(trozo);
export const todo = (x) => JSON.stringify(x ?? '');

/** Centavos enteros: nada de arrastrar decimales de punto flotante. */
export const cts = (n) => Math.round(Number(n) * 100);
export const pesos = (c) => (c / 100).toFixed(2);
/** Costos de cuatro decimales, en diezmilésimas enteras. */
export const dmil = (n) => Math.round(Number(n) * 10000);
export const soloNumero = (t) => (t ?? '').replace(/[^\d.-]/g, '');

/** Limpieza común de lo observado: consola, 5xx, 404 inesperados y desplazamiento horizontal a 1280×720. */
export function limpieza(v, etiqueta = '') {
  const e = etiqueta ? `${etiqueta}: ` : '';
  igual(e + 'Errores de consola', v.consola.length, 0);
  comprueba(e + 'Detalle de errores de consola', v.consola.length === 0, todo(v.consola));
  igual(e + 'Respuestas 5xx', v.http5xx.length, 0);
  comprueba(e + 'Detalle de 5xx', v.http5xx.length === 0, todo(v.http5xx));
  igual(e + 'Respuestas 404 inesperadas', v.respuestas404.length, 0);
  comprueba(e + 'Detalle de 404', v.respuestas404.length === 0, todo(v.respuestas404));
  igual(e + 'Pantallas con desplazamiento horizontal a 1280×720', v.desbordes.length, 0);
  comprueba(e + 'Detalle de desbordes', v.desbordes.length === 0, todo(v.desbordes));
  const tapados = v.tapados ?? [];
  igual(e + 'Botones visibles tapados o fuera de la pantalla a 1280×720', tapados.length, 0);
  comprueba(e + 'Detalle de botones tapados', tapados.length === 0, todo(tapados));
}

/** Imprime el resumen y devuelve cuántas fallaron. */
export function resumen(v, capturas) {
  const falla = resultados.filter((r) => !r.ok);
  console.log('\nRESULTADOS');
  for (const r of resultados)
    console.log(r.ok ? ' ok  ' : ' FALLA', r.nombre, r.ok ? '' : '→ ' + r.detalle);
  console.log(
    `\n${resultados.length - falla.length} de ${resultados.length} comprobaciones pasan.`,
  );
  for (const [n, t] of Object.entries(v))
    console.log(
      `Tiempos de ${n}:`,
      t.map((x) => `${x.nombre.split('.')[0]} ${Math.round(x.ms / 1000)}s`).join(' · '),
    );
  console.log('Capturas en:', capturas);
  return falla.length;
}
