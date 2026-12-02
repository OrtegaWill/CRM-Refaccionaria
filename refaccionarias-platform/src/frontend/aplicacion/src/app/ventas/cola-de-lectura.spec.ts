import type { ResultadoApi, RespuestaDeMostrador, ResultadoDeMostrador } from '@nucleo/ventas';
import { ColaDeLectura } from './cola-de-lectura';

const P = (n: number): ResultadoDeMostrador => ({
  conceptoId: `c-${n}`,
  codigo: `COD-${n}`,
  nombre: `Producto ${n}`,
});
const uno = (r: ResultadoDeMostrador): ResultadoApi<RespuestaDeMostrador> => ({
  ok: true,
  valor: { datos: [r], total: 1 },
});
const varios = (rs: ResultadoDeMostrador[]): ResultadoApi<RespuestaDeMostrador> => ({
  ok: true,
  valor: { datos: rs, total: rs.length },
});
const nada: ResultadoApi<RespuestaDeMostrador> = { ok: true, valor: { datos: [], total: 0 } };
const falla: ResultadoApi<RespuestaDeMostrador> = {
  ok: false,
  error: { clase: 'sin-red', mensaje: 'Sin conexión con el servidor.', recargar: false },
};
const tick = () => new Promise((r) => setTimeout(r, 0));

/** Un buscador de respuesta diferida: cada búsqueda queda esperando hasta que la prueba la resuelve. */
function buscadorDiferido() {
  const pendientes: { q: string; resolver: (r: ResultadoApi<RespuestaDeMostrador>) => void }[] = [];
  return {
    pendientes,
    buscador: {
      buscar: (q: string) =>
        new Promise<ResultadoApi<RespuestaDeMostrador>>((resolver) =>
          pendientes.push({ q, resolver }),
        ),
    },
  };
}

function nueva() {
  const d = buscadorDiferido();
  const agregados: string[] = [];
  const cola = new ColaDeLectura(d.buscador, (r) => agregados.push(r.codigo));
  return { ...d, cola, agregados };
}

describe('Cola de lectura del mostrador (IT-033, revisión; lector rápido)', () => {
  it('dos códigos antes de la primera respuesta: ambos entran, en orden', async () => {
    const { cola, pendientes, agregados } = nueva();
    cola.encolar('COD-1');
    cola.encolar('COD-2');
    expect(pendientes).toHaveLength(2); // las dos búsquedas salieron sin esperar
    pendientes[0].resolver(uno(P(1)));
    pendientes[1].resolver(uno(P(2)));
    await tick();
    expect(agregados).toEqual(['COD-1', 'COD-2']);
    expect(cola.ocupada()).toBe(false);
  });

  it('el mismo código dos veces suma dos: se agrega dos veces', async () => {
    const { cola, pendientes, agregados } = nueva();
    cola.encolar('COD-1');
    cola.encolar('COD-1');
    pendientes.forEach((p) => p.resolver(uno(P(1))));
    await tick();
    expect(agregados).toEqual(['COD-1', 'COD-1']);
  });

  it('respuestas fuera de orden: se agregan en el orden de lectura', async () => {
    const { cola, pendientes, agregados } = nueva();
    for (const n of [1, 2, 3]) cola.encolar(`COD-${n}`);
    pendientes[2].resolver(uno(P(3)));
    pendientes[0].resolver(uno(P(1)));
    await tick();
    // El tercero ya respondió, pero espera al segundo.
    expect(agregados).toEqual(['COD-1']);
    expect(cola.esperando()).toHaveLength(2);
    pendientes[1].resolver(uno(P(2)));
    await tick();
    expect(agregados).toEqual(['COD-1', 'COD-2', 'COD-3']);
  });

  it('un código que no existe no detiene a los siguientes y queda visible hasta atenderlo', async () => {
    const { cola, pendientes, agregados } = nueva();
    cola.encolar('NO-EXISTE');
    cola.encolar('COD-2');
    pendientes[0].resolver(nada);
    pendientes[1].resolver(uno(P(2)));
    await tick();
    expect(agregados).toEqual(['COD-2']);
    expect(cola.porAtender().map((l) => [l.codigo, l.estado])).toEqual([
      ['NO-EXISTE', 'sin-resultados'],
    ]);
    expect(cola.ocupada()).toBe(true);
    cola.descartar(cola.porAtender()[0].id);
    expect(cola.ocupada()).toBe(false);
  });

  it('un código con varios resultados no detiene a los siguientes; se elige uno y entra', async () => {
    const { cola, pendientes, agregados } = nueva();
    cola.encolar('filtro');
    cola.encolar('COD-2');
    pendientes[0].resolver(varios([P(7), P(8)]));
    pendientes[1].resolver(uno(P(2)));
    await tick();
    expect(agregados).toEqual(['COD-2']);
    const l = cola.porAtender()[0];
    expect(l.estado).toBe('varios');
    expect(l.resultados.map((r) => r.codigo)).toEqual(['COD-7', 'COD-8']);
    cola.elegir(l.id, l.resultados[1]);
    expect(agregados).toEqual(['COD-2', 'COD-8']);
    expect(cola.ocupada()).toBe(false);
  });

  it('con varios resultados, si el primero es exactamente el código leído se agrega sin preguntar', async () => {
    const { cola, pendientes, agregados } = nueva();
    cola.encolar('cod-7');
    pendientes[0].resolver(varios([P(7), P(8)]));
    await tick();
    expect(agregados).toEqual(['COD-7']);
  });

  it('una búsqueda que falla por red no se pierde: queda con su error y al reintentar entra', async () => {
    const { cola, pendientes, agregados } = nueva();
    cola.encolar('COD-1');
    cola.encolar('COD-2');
    pendientes[0].resolver(falla);
    pendientes[1].resolver(uno(P(2)));
    await tick();
    expect(agregados).toEqual(['COD-2']);
    const l = cola.porAtender()[0];
    expect(l.estado).toBe('error');
    expect(l.error?.mensaje).toContain('Sin conexión');
    cola.reintentar(l.id);
    expect(pendientes).toHaveLength(3);
    expect(cola.esperando()).toHaveLength(1);
    pendientes[2].resolver(uno(P(1)));
    await tick();
    expect(agregados).toEqual(['COD-2', 'COD-1']);
    expect(cola.ocupada()).toBe(false);
  });

  it('un buscador que lanza una excepción se trata como error de búsqueda, no se pierde la lectura', async () => {
    const agregados: string[] = [];
    const cola = new ColaDeLectura({ buscar: () => Promise.reject(new Error('boom')) }, (r) =>
      agregados.push(r.codigo),
    );
    cola.encolar('COD-1');
    await tick();
    expect(cola.porAtender()[0].estado).toBe('error');
  });

  it('mientras haya una lectura esperando o sin atender la cola está ocupada (no se cobra)', async () => {
    const { cola, pendientes } = nueva();
    expect(cola.ocupada()).toBe(false);
    cola.encolar('COD-1');
    expect(cola.ocupada()).toBe(true);
    pendientes[0].resolver(nada);
    await tick();
    expect(cola.ocupada()).toBe(true);
  });

  it('un código vacío no entra', () => {
    const { cola, pendientes } = nueva();
    cola.encolar('   ');
    expect(pendientes).toHaveLength(0);
  });

  it('vaciar (la sesión terminó) descarta todo y lo que llegue después no entra a ningún ticket', async () => {
    const { cola, pendientes, agregados } = nueva();
    cola.encolar('COD-1');
    cola.vaciar();
    pendientes[0].resolver(uno(P(1)));
    await tick();
    expect(agregados).toEqual([]);
    expect(cola.ocupada()).toBe(false);
  });

  it('20 códigos seguidos con respuesta diferida y revuelta: los 20 entran, en orden', async () => {
    const { cola, pendientes, agregados } = nueva();
    const codigos = Array.from({ length: 20 }, (_, i) => i + 1);
    for (const n of codigos) cola.encolar(`COD-${n}`);
    expect(pendientes).toHaveLength(20);
    // Llegan al revés.
    for (const n of [...codigos].reverse()) pendientes[n - 1].resolver(uno(P(n)));
    await tick();
    expect(agregados).toEqual(codigos.map((n) => `COD-${n}`));
    expect(cola.ocupada()).toBe(false);
  });
});
