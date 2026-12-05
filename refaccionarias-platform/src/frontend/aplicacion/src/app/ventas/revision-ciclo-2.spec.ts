import { TestBed } from '@angular/core/testing';
import { SesionServicio } from '@nucleo';
import { BUSCADOR_DE_MOSTRADOR } from '@nucleo/ventas';
import type { ResultadoApi, RespuestaDeMostrador } from '@nucleo/ventas';
import { usarPestana } from '@nucleo/pos';
import type { Pestana } from '@nucleo/pos';
import { asentar, boton, conSesion, configurar, escribir, limpiar } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import {
  PERMISOS_DE_VENTA,
  POS,
  PRODUCTOS,
  TURNO_ABIERTO,
  VEN,
  calculoDePrueba,
  conBuscador,
  pulsar,
  responderCalculos,
} from '../../pruebas/ven';
import { VentaMostrador } from './venta-mostrador';

interface Pendiente {
  q: string;
  resolver: (r: ResultadoApi<RespuestaDeMostrador>) => void;
}

/** Respuestas que llegan cuando la prueba quiere; «NO-EXISTE» responde sin resultados. */
function diferido() {
  const pendientes: Pendiente[] = [];
  const respuesta = (q: string): ResultadoApi<RespuestaDeMostrador> => {
    const datos = PRODUCTOS.filter((p) => p.codigo === q).map(({ conceptoId, codigo, nombre }) => ({
      conceptoId,
      codigo,
      nombre,
    }));
    return { ok: true, valor: { datos, total: datos.length } };
  };
  return {
    pendientes,
    resolver: (i: number) => pendientes[i].resolver(respuesta(pendientes[i].q)),
    proveedor: {
      provide: BUSCADOR_DE_MOSTRADOR,
      useValue: {
        buscar: (q: string) =>
          new Promise<ResultadoApi<RespuestaDeMostrador>>((resolver) => {
            if (q === 'NO-EXISTE') resolver(respuesta(q));
            else pendientes.push({ q, resolver });
          }),
      },
    },
  };
}

async function montar(extra: Parameters<typeof configurar>[2] = []) {
  const ctl = configurar([], { banderas: { venPos: true } }, [conBuscador(), ...extra]);
  await conSesion(ctl, permisos(...PERMISOS_DE_VENTA));
  const f = TestBed.createComponent(VentaMostrador);
  f.detectChanges();
  ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
type M = Awaited<ReturnType<typeof montar>>;
const campo = (m: M) => m.el.querySelector('ui-busqueda input') as HTMLInputElement;
const leer = (m: M, codigo: string) => {
  escribir(campo(m), codigo);
  pulsar('Enter', campo(m));
};
const codigos = (m: M) =>
  Array.from(m.el.querySelectorAll('[data-linea] .codigo')).map((l) => l.textContent?.trim());
const sesion = () =>
  TestBed.inject(SesionServicio) as unknown as {
    _estado: { set(v: string): void };
    _usuario: { set(v: string): void };
  };

describe('La cola pertenece a UN ticket (IT-033, revisión ciclo 2)', () => {
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });

  /** Un ticket con COD-002 ya en el carrito y una lectura de COD-001 todavía en camino. */
  async function conLecturaPendiente(extra: Parameters<typeof configurar>[2] = []) {
    const d = diferido();
    const m = await montar([d.proveedor, ...extra]);
    leer(m, 'COD-002');
    await asentar(m.f);
    d.resolver(0);
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    leer(m, 'COD-001');
    await asentar(m.f);
    return { d, m };
  }

  it('cancelar la venta con una respuesta pendiente: lo que llegue después no entra al ticket nuevo', async () => {
    const { d, m } = await conLecturaPendiente();
    boton(m.el, 'Cancelar venta')?.click();
    await asentar(m.f);
    boton(document.body, 'Cancelar venta')?.click();
    for (const b of Array.from(document.querySelectorAll('.cdk-overlay-container button')))
      if (b.textContent?.includes('Cancelar venta')) (b as HTMLButtonElement).click();
    await asentar(m.f);
    expect(codigos(m)).toEqual([]);
    d.resolver(1);
    await asentar(m.f);
    m.ctl.expectNone(`${VEN}/precios/calcular`);
    expect(codigos(m)).toEqual([]);
    expect(m.el.querySelector('[data-lecturas]')).toBeNull();
  });

  it('dejar en espera con una lectura en camino: espera a que termine y la lleva consigo', async () => {
    const { d, m } = await conLecturaPendiente();
    pulsar('F8');
    await asentar(m.f);
    m.ctl.expectNone(`${POS}/ventas-espera`); // todavía hay un código en camino
    d.resolver(1);
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    const q = m.ctl.expectOne(`${POS}/ventas-espera`);
    expect(q.request.body.lineas.map((l: { conceptoId: string }) => l.conceptoId).sort()).toEqual([
      'c-1',
      'c-2',
    ]);
  });

  it('dejar en espera con un código sin atender: avisa y no lo pierde en silencio', async () => {
    const { d, m } = await conLecturaPendiente();
    leer(m, 'NO-EXISTE');
    d.resolver(1);
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    pulsar('F8');
    await asentar(m.f);
    m.ctl.expectNone(`${POS}/ventas-espera`);
    expect(m.el.querySelector('[data-error-accion]')?.textContent).toContain(
      'no se pierde ninguno sin decirlo',
    );
    expect(m.el.querySelector('[data-estado="sin-resultados"]')).not.toBeNull();
  });

  it('recuperar otra venta con una respuesta pendiente: lo que llegue después no entra a la recuperada', async () => {
    const { d, m } = await conLecturaPendiente();
    (m.f.componentInstance as unknown as { cargarTicket(v: object): void }).cargarTicket({
      id: 've-1',
      cliente: null,
      lineas: [
        {
          lineaId: 'l-9',
          conceptoId: 'c-3',
          codigo: 'COD-003',
          nombre: 'Concepto de prueba tres',
          cantidad: 2,
        },
      ],
      creadaPor: { id: 'u', nombre: 'n' },
      creadaEn: '2026-12-02T09:00:00-06:00',
    });
    await asentar(m.f);
    d.resolver(1);
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    expect(codigos(m)).toEqual(['COD-003']);
  });

  it.each([
    ['la sesión terminó', () => sesion()._estado.set('sin-sesion')],
    ['entró otra persona', () => sesion()._usuario.set('otra-persona')],
  ])('%s con una respuesta pendiente: nada pasa a la siguiente persona', async (_n, accion) => {
    const { d, m } = await conLecturaPendiente();
    accion();
    await asentar(m.f);
    expect(codigos(m)).toEqual([]);
    d.resolver(1);
    await asentar(m.f);
    m.ctl.expectNone(`${VEN}/precios/calcular`);
    expect(codigos(m)).toEqual([]);
  });

  it('con una petición colgada y ticket nuevo, las lecturas del ticket nuevo entran', async () => {
    const { d, m } = await conLecturaPendiente(); // COD-001 nunca responde
    sesion()._estado.set('sin-sesion');
    await asentar(m.f);
    sesion()._estado.set('activa');
    await asentar(m.f);
    leer(m, 'COD-003');
    await asentar(m.f);
    d.resolver(2);
    await asentar(m.f);
    const [q] = m.ctl.match(`${VEN}/precios/calcular`);
    q.flush(calculoDePrueba(q.request.body.lineas));
    await asentar(m.f);
    expect(codigos(m)).toEqual(['COD-003']);
  });
});

describe('Diario: recarga de la misma pestaña, duplicada y pestaña en segundo plano (IT-033, revisión ciclo 2)', () => {
  const CLAVE = 'pos.diario-de-cobros';
  let anterior: Pestana;
  afterEach(() => {
    if (anterior) usarPestana(anterior);
    limpiar();
    localStorage.clear();
  });
  const entrada = (dueno: string, antiguedadMs: number) =>
    localStorage.setItem(
      CLAVE,
      JSON.stringify([
        {
          usuarioId: 'ana',
          tipo: 'venta',
          clave: 'k-1',
          documentoId: 'doc-x',
          pagoIds: ['pg-1'],
          dueno,
          latido: Date.now() - antiguedadMs,
        },
      ]),
    );
  const pestana = (dueno: string, viva: boolean | null): Pestana => ({
    dueno: () => dueno,
    lista: Promise.resolve(),
    vivaDe: async () => viva,
  });

  it('al recargar la MISMA pestaña el dueño es el mismo: se recupera al instante, sin decir «otra pestaña»', async () => {
    anterior = usarPestana(pestana('mia', null));
    entrada('mia', 2000);
    const m = await montar();
    m.ctl.expectOne(`${VEN}/documentos/doc-x`).flush({}, { status: 404, statusText: 'x' });
    await asentar(m.f);
    // H8 (DEC-214): el 404 solo no basta; la sonda de la clave lo cierra.
    m.ctl
      .expectOne((r) => r.url === `${POS}/ventas` && r.method === 'POST' && r.body === null)
      .flush({ codigo: 'core.peticion_mal_formada' }, { status: 400, statusText: 'Bad Request' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-otra-pestana]')).toBeNull();
    expect(localStorage.getItem(CLAVE)).toBeNull();
  });

  it('una pestaña duplicada (otro dueño) con la original viva no toca su cobro y lo dice', async () => {
    anterior = usarPestana(pestana('copia', true));
    entrada('original', 2000);
    const m = await montar();
    m.ctl.expectNone(`${VEN}/documentos/doc-x`);
    expect(m.el.querySelector('[data-otra-pestana]')).not.toBeNull();
    expect(JSON.parse(localStorage.getItem(CLAVE) ?? '[]')).toHaveLength(1);
  });

  it('con Web Locks, una pestaña viva en segundo plano con el latido viejo no se da por muerta', async () => {
    anterior = usarPestana(pestana('copia', true));
    entrada('original', 400_000); // el reloj diría que murió; el candado dice que vive
    const m = await montar();
    m.ctl.expectNone(`${VEN}/documentos/doc-x`);
    expect(m.el.querySelector('[data-otra-pestana]')).not.toBeNull();
    expect(JSON.parse(localStorage.getItem(CLAVE) ?? '[]')).toHaveLength(1);
  });

  it('si el candado dice que la otra pestaña ya no está y el latido venció, se recupera', async () => {
    anterior = usarPestana(pestana('copia', false));
    entrada('original', 400_000);
    const m = await montar();
    m.ctl.expectOne(`${VEN}/documentos/doc-x`).flush({}, { status: 404, statusText: 'x' });
    await asentar(m.f);
    // H8 (DEC-214): el 404 solo no basta; la sonda de la clave lo cierra.
    m.ctl
      .expectOne((r) => r.url === `${POS}/ventas` && r.method === 'POST' && r.body === null)
      .flush({ codigo: 'core.peticion_mal_formada' }, { status: 400, statusText: 'Bad Request' });
    await asentar(m.f);
    expect(localStorage.getItem(CLAVE)).toBeNull();
  });
});

// El dueño de la pestaña vive en la memoria de sesión: cada prueba empieza sin nada guardado.
afterEach(() => sessionStorage.clear());
