import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, conSesion, escribir, limpiar } from '../../pruebas/aplicacion';
import { TAL, configurarTaller, permisosTal } from './ayudas-de-prueba';
import { Surtido, disponibilidadDe } from './surtido';

const BASE = `${TAL}/ordenes/o-1`;
const FILA = {
  ordenId: 'o-1',
  folio: 'S-000001',
  estadoOrden: 'autorizada',
  unidad: { identificador: 'ECO-1', descripcion: 'Unidad de prueba' },
  tecnicoResponsable: { id: 't-1', nombre: 'Técnico Ficticio' },
  lineaId: 'l-1',
  conceptoId: 'c-9',
  codigo: 'BAL-1',
  descripcion: 'Balata ficticia',
  unidadMedida: 'Pieza',
  almacenId: 'a-1',
  autorizada: 4,
  consumida: 1,
  noRequerida: 0,
  pendiente: 3,
  reservada: 2,
  porSurtir: 1,
  disponible: 2,
  solicitadaEn: null,
  solicitadaPor: null,
  nota: null,
};
const OTRA = { ...FILA, lineaId: 'l-2', codigo: 'FIL-2', descripcion: 'Filtro ficticio' };
const ASIGNACIONES = {
  datos: [
    {
      id: 'as-1',
      papel: 'responsable',
      tecnico: { id: 't-1', nombre: 'Técnico Ficticio' },
      hasta: null,
    },
  ],
  total: 1,
};
const pagina = (datos: object[]) => ({ datos, total: datos.length, pagina: 1, tamano: 25 });
const esPendientes = (x: { url: string }) => x.url === `${TAL}/surtido-pendiente`;

async function montar(
  filas: object[] = [FILA, OTRA],
  permisos = ['tal.orden.consultar', 'tal.refaccion.entregar', 'tal.refaccion.devolver'],
) {
  const ctl = configurarTaller();
  await conSesion(ctl, permisosTal(...permisos));
  const f = TestBed.createComponent(Surtido);
  f.detectChanges();
  ctl.expectOne(esPendientes).flush(pagina(filas));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
type Montado = Awaited<ReturnType<typeof montar>>;
const pulsar = async (m: Montado, selector: string) => {
  m.el.querySelector<HTMLButtonElement>(selector)!.click();
  await asentar(m.f);
};
const elegir = async (m: Montado, linea = 'l-1') => {
  await pulsar(m, `[data-pendiente="${linea}"] [data-elegir]`);
  m.ctl.expectOne((x) => x.url === `${BASE}/asignaciones`).flush(ASIGNACIONES);
  await asentar(m.f);
};
const poner = async (m: Montado, selector: string, valor: string) => {
  escribir(m.el.querySelector(selector), valor);
  await asentar(m.f);
};
const leer = async (m: Montado, codigo: string) => {
  const campo = m.el.querySelector<HTMLInputElement>('[data-lector]')!;
  campo.value = codigo;
  campo.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
  await asentar(m.f);
};

describe('Surtido del taller (IT-552; OC-24, SPEC-TAL-003 §6.1 punto 11)', () => {
  afterEach(() => {
    vi.useRealTimers();
    limpiar();
  });

  it('lista los pendientes sin importes, con su insignia, y el panel propone lo reservado', async () => {
    const m = await montar();
    expect(m.el.textContent).toContain('Balata ficticia');
    expect(m.el.textContent).toContain('Parcial');
    expect(m.el.textContent).not.toContain('$');
    expect(disponibilidadDe({ ...FILA, porSurtir: 0 }).texto).toBe('Reservada');
    expect(disponibilidadDe({ ...FILA, reservada: 0 }).texto).toBe('Sin existencia');
    await elegir(m);
    expect(m.el.querySelector<HTMLInputElement>('[data-cantidad]')!.value).toBe('2');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('IT-872: al pulsar «Entregar» el panel se lleva a la vista con el foco dentro; al cancelar vuelve al botón', async () => {
    const vista = vi.fn();
    const original = HTMLElement.prototype.scrollIntoView;
    HTMLElement.prototype.scrollIntoView = vista;
    try {
      const m = await montar();
      const boton = m.el.querySelector<HTMLButtonElement>('[data-pendiente="l-2"] [data-elegir]')!;
      await elegir(m, 'l-2');
      const panel = m.el.querySelector<HTMLElement>('[data-panel-entrega]')!;
      expect(vista).toHaveBeenCalled();
      expect(vista.mock.contexts.at(-1)).toBe(panel);
      expect(panel.contains(document.activeElement)).toBe(true);
      await pulsar(m, '[data-cerrar-entrega]');
      expect(m.el.querySelector('[data-panel-entrega]')).toBeNull();
      expect(document.activeElement).toBe(boton);
    } finally {
      HTMLElement.prototype.scrollIntoView = original;
    }
  });

  it('entrega: cuerpo exacto, rechaza «1,5» y relee la lista', async () => {
    const m = await montar();
    await elegir(m);
    await poner(m, '[data-cantidad]', '1,5');
    await pulsar(m, '[data-entregar]');
    expect(m.el.textContent).toContain('punto decimal');
    m.ctl.expectNone(`${BASE}/lineas/l-1/entregas`);
    await poner(m, '[data-cantidad]', '1.5');
    await pulsar(m, '[data-entregar]');
    const r = m.ctl.expectOne(`${BASE}/lineas/l-1/entregas`);
    const cuerpo = r.request.body as Record<string, unknown>;
    expect(cuerpo).toEqual({ entregaId: cuerpo['entregaId'], cantidad: 1.5, tecnicoId: 't-1' });
    expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
    r.flush({ entregaId: 'e-1', version: 3 }, { status: 201, statusText: 'Created' });
    await asentar(m.f);
    m.ctl.expectOne(esPendientes).flush(pagina([OTRA]));
    await asentar(m.f);
    expect(m.el.querySelector('[data-hecho]')!.textContent).toContain('Entregado: 1.5');
    expect(m.el.querySelector('[data-panel-entrega]')).toBeNull();
  });

  it('respuesta perdida: se repite con la misma clave y el mismo cuerpo, nada más sale', async () => {
    const m = await montar();
    await elegir(m);
    await pulsar(m, '[data-entregar]');
    const primero = m.ctl.expectOne(`${BASE}/lineas/l-1/entregas`);
    primero.flush(null, { status: 503, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-por-confirmar]')).not.toBeNull();
    expect(m.el.querySelector<HTMLButtonElement>('[data-entregar]')!.disabled).toBe(true);
    await pulsar(m, '[data-repetir-envio]');
    const segundo = m.ctl.expectOne(`${BASE}/lineas/l-1/entregas`);
    expect(segundo.request.headers.get('Idempotency-Key')).toBe(
      primero.request.headers.get('Idempotency-Key'),
    );
    expect(segundo.request.body).toEqual(primero.request.body);
    segundo.flush(
      {
        codigo: 'tal.entrega_refaccion.ya_registrada',
        entrega: { cantidad: 2, creadoEn: '2026-12-12T10:00:00Z' },
      },
      { status: 409, statusText: 'x' },
    );
    await asentar(m.f);
    m.ctl.expectOne(esPendientes).flush(pagina([FILA]));
    await asentar(m.f);
    expect(m.el.querySelector('[data-hecho]')!.textContent).toContain(
      'Esa entrega ya estaba registrada: 2 Pieza',
    );
    expect(m.el.querySelector('[data-error-envio]')).toBeNull();
  });

  it('BR-INV-006: enseña lo disponible y la misma captura conserva su entregaId', async () => {
    const m = await montar();
    await elegir(m);
    await pulsar(m, '[data-entregar]');
    const primero = m.ctl.expectOne(`${BASE}/lineas/l-1/entregas`);
    primero.flush({ codigo: 'BR-INV-006', disponible: 1 }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-envio]')!.textContent).toContain('BR-INV-006');
    expect(m.el.querySelector('[data-error-envio]')!.textContent).toContain('Disponible: 1');
    await pulsar(m, '[data-entregar]');
    const segundo = m.ctl.expectOne(`${BASE}/lineas/l-1/entregas`);
    expect((segundo.request.body as Record<string, unknown>)['entregaId']).toBe(
      (primero.request.body as Record<string, unknown>)['entregaId'],
    );
    segundo.flush({ codigo: 'BR-TAL-008', pendiente: 0.5 }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    m.ctl.expectOne(esPendientes).flush(pagina([FILA]));
    await asentar(m.f);
  });

  it('lector: elige la línea de la pieza; la de otra línea avisa y no entrega', async () => {
    const m = await montar();
    await leer(m, 'nada');
    expect(m.el.querySelector('[data-aviso-lector]')!.textContent).toContain('no está');
    await leer(m, 'bal-1');
    m.ctl.expectOne((x) => x.url === `${BASE}/asignaciones`).flush(ASIGNACIONES);
    await asentar(m.f);
    expect(m.el.querySelector('[data-panel-entrega]')!.textContent).toContain('Balata ficticia');
    await leer(m, 'FIL-2');
    expect(m.el.querySelector('[data-aviso-lector]')!.textContent).toContain('otra línea');
    m.ctl.expectNone((x) => x.method === 'POST');
  });

  it('se vuelve a leer cada 30 segundos', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] });
    const m = await montar();
    vi.advanceTimersByTime(30_000);
    m.ctl.expectOne(esPendientes).flush(pagina([OTRA]));
    await asentar(m.f);
    expect(m.el.textContent).not.toContain('Balata ficticia');
  });

  it('sin permiso de devolver no hay «Devolver»', async () => {
    const m = await montar([FILA], ['tal.orden.consultar', 'tal.refaccion.entregar']);
    expect(m.el.querySelector('[data-devolver]')).toBeNull();
  });

  describe('devolución desde la entrega (BR-TAL-009)', () => {
    const ENTREGAS = {
      elementos: [
        {
          id: 'e-1',
          lineaId: 'l-1',
          sentido: 'entrega',
          cantidad: 0.3,
          tecnicoId: 't-1',
          entregaOriginalId: null,
          creadoEn: '2026-12-12T10:00:00Z',
        },
        {
          id: 'd-1',
          lineaId: 'l-1',
          sentido: 'devolucion',
          cantidad: 0.1,
          tecnicoId: 't-1',
          entregaOriginalId: 'e-1',
          creadoEn: '2026-12-12T11:00:00Z',
        },
      ],
    };
    const abrir = async () => {
      const m = await montar();
      await pulsar(m, '[data-pendiente="l-1"] [data-devolver]');
      m.ctl.expectOne(`${BASE}/lineas/l-1/entregas`).flush(ENTREGAS);
      m.ctl.expectOne((x) => x.url === `${BASE}/asignaciones`).flush(ASIGNACIONES);
      await asentar(m.f);
      return m;
    };
    const marcar = async (m: Montado, selector: string) => {
      const c = m.el.querySelector<HTMLInputElement>(selector)!;
      c.click();
      c.dispatchEvent(new Event('change'));
      await asentar(m.f);
    };
    const escoger = async (m: Montado, selector: string, valor: string) => {
      const s = m.el.querySelector<HTMLSelectElement>(selector)!;
      s.value = valor;
      s.dispatchEvent(new Event('change'));
      await asentar(m.f);
    };

    it('nada preseleccionado; no deja devolver más de lo que queda (0.3 - 0.1 = 0.2)', async () => {
      const m = await abrir();
      expect(m.el.textContent).toContain('se pueden devolver 0.2');
      expect(m.el.querySelector<HTMLInputElement>('[name="reponer"]:checked')).toBeNull();
      expect(m.el.querySelector<HTMLInputElement>('[name="condicion"]:checked')).toBeNull();
      expect(await violacionesAxe(m.el)).toEqual([]);
      await poner(m, 'app-taller-devolucion [data-cantidad]', '0.21');
      await pulsar(m, '[data-confirmar-devolucion]');
      expect(m.el.querySelector('[data-error-captura]')!.textContent).toContain('BR-TAL-009');
      m.ctl.expectNone(`${BASE}/lineas/l-1/devoluciones`);
    });

    it('cuerpo exacto; la pieza dañada es no vendible y pide nota; almacén si el servidor no lo sabe', async () => {
      const m = await abrir();
      await escoger(m, '[data-motivo]', 'danada');
      await marcar(m, '[name="reponer"][value="si"]');
      await pulsar(m, '[data-confirmar-devolucion]');
      expect(m.el.querySelector('[data-error-captura]')!.textContent).toContain('dañada');
      await poner(m, '[data-nota]', 'Rota al instalar');
      await pulsar(m, '[data-confirmar-devolucion]');
      const r = m.ctl.expectOne(`${BASE}/lineas/l-1/devoluciones`);
      const cuerpo = r.request.body as Record<string, unknown>;
      expect(cuerpo).toEqual({
        devolucionId: cuerpo['devolucionId'],
        entregaOriginalId: 'e-1',
        cantidad: 0.2,
        motivo: 'danada',
        condicion: 'noVendible',
        reponer: true,
        tecnicoId: 't-1',
        nota: 'Rota al instalar',
      });
      r.flush({ codigo: 'tal.almacen.no_definido' }, { status: 422, statusText: 'x' });
      await asentar(m.f);
      m.ctl
        .expectOne((x) => x.url.endsWith('/inv/almacenes'))
        .flush({ datos: [{ id: 'a-9', nombre: 'Merma ficticia' }], total: 1 });
      await asentar(m.f);
      await escoger(m, '[data-almacen]', 'a-9');
      await pulsar(m, '[data-confirmar-devolucion]');
      const s = m.ctl.expectOne(`${BASE}/lineas/l-1/devoluciones`);
      expect((s.request.body as Record<string, unknown>)['almacenDestinoId']).toBe('a-9');
      s.flush({ entregaId: 'd-2', version: 4 }, { status: 201, statusText: 'Created' });
      await asentar(m.f);
      m.ctl.expectOne(esPendientes).flush(pagina([FILA]));
      await asentar(m.f);
      expect(m.el.querySelector('[data-hecho]')!.textContent).toContain('Devolución registrada');
    });
  });
});
