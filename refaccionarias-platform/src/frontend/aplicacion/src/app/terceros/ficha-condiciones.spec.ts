import { TestBed } from '@angular/core/testing';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  conSesion,
  escribir,
  limpiar,
} from '../../pruebas/aplicacion';
import { ANA, configurarConRuta } from '../../pruebas/ter-cat';
import { TerceroFicha } from './tercero-ficha';

const T = `${API}/ter/terceros/t-1`;
const CLASIF = `${API}/ter/clasificaciones?pagina=1&tamano=200`;
const pag = (datos: object[]) => ({ datos, pagina: 1, tamano: 200, total: datos.length });

/** Instantes armados con la hora del equipo: el resultado no depende de la zona del ejecutor. */
const inicio = (dia: number) => new Date(2026, 11, dia, 0, 0, 0, 0).toISOString();
const fin = (dia: number) => new Date(2026, 11, dia, 23, 59, 59, 999).toISOString();

describe('IT-280: vigencia por día del descuento de cliente (BR-VEN-005, DEC-218)', () => {
  afterEach(() => limpiar());

  async function montar(
    descuentoDesde: string | null,
    descuentoHasta: string | null,
    exigeUnidad?: boolean,
  ) {
    const ctl = configurarConRuta('t-1', {});
    await conSesion(
      ctl,
      ['ter.tercero.consultar', 'ter.tercero.condiciones'].map((permiso) => ({
        permiso,
        limite: null,
      })),
    );
    const f = TestBed.createComponent(TerceroFicha);
    f.detectChanges();
    ctl.expectOne(T).flush(ANA);
    ctl.expectOne(CLASIF).flush(pag([]));
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    boton(el, 'Condiciones')?.click();
    await asentar(f);
    ctl.expectOne(`${T}/condiciones`).flush({
      cliente: {
        listaPrecioId: null,
        descuentoPorcentaje: 5,
        descuentoDesde,
        descuentoHasta,
        descuentoTope: null,
        vendedorId: null,
        ...(exigeUnidad !== undefined ? { exigeUnidad } : {}),
        version: 6,
      },
      proveedor: null,
    });
    await asentar(f);
    ctl.match((r) => r.url.startsWith(`${API}/cat/listas-precio`)).forEach((r) => r.flush(pag([])));
    ctl.match((r) => r.url.startsWith(`${API}/core/usuarios`)).forEach((r) => r.flush(pag([])));
    ctl
      .match((r) => r.url.startsWith(`${API}/core/catalogos/monedas`))
      .forEach((r) => r.flush(pag([])));
    await asentar(f);
    const campo = (etiqueta: string) => campoPorEtiqueta(el, etiqueta) as HTMLInputElement;
    const guardar = async () => {
      await asentar(f);
      boton(el, 'Guardar condiciones')?.click();
      await asentar(f);
      const dialogo = document.querySelector('.ui-dialogo') as HTMLElement;
      escribir(campoPorEtiqueta(dialogo, 'Motivo'), 'motivo de prueba');
      await asentar(f);
      boton(dialogo, 'Guardar condiciones')?.click();
      await asentar(f);
      return ctl.expectOne(`${T}/condiciones`).request.body.cliente;
    };
    const casilla = () => el.querySelector('[data-exige-unidad]') as HTMLInputElement;
    return { campo, guardar, casilla, el };
  }

  const DESDE = 'Descuento desde (AAAA-MM-DD)';
  const HASTA = 'Descuento hasta (AAAA-MM-DD)';

  it('«desde D hasta D» manda el día completo del equipo', async () => {
    const m = await montar(null, null);
    escribir(m.campo(DESDE), '2026-12-05');
    escribir(m.campo(HASTA), '2026-12-05');
    const c = await m.guardar();
    expect(c.descuentoDesde).toBe(inicio(5));
    expect(c.descuentoHasta).toBe(fin(5));
  });

  it('volver a guardar no corre el día; una guardada a las 00:00 pasa a incluir su día', async () => {
    const m = await montar(inicio(1), inicio(10));
    expect(m.campo(DESDE).value).toBe('2026-12-01');
    expect(m.campo(HASTA).value).toBe('2026-12-10');
    const c = await m.guardar();
    expect(c.descuentoDesde).toBe(inicio(1));
    expect(c.descuentoHasta).toBe(fin(10));
  });

  describe('IT-612: marca «exige unidad en cada venta» (SPEC-VEN-004, BR-VEN-014)', () => {
    it('se muestra como viene y, sin tocarla, guardar no la manda: la marca se conserva (mutación 5)', async () => {
      const m = await montar(null, null, true);
      expect(m.casilla().checked).toBe(true);
      expect(m.casilla().closest('label')?.textContent).toContain('Exige unidad en cada venta');
      const c = await m.guardar();
      expect(Object.keys(c)).not.toContain('exigeUnidad');
      expect(c.version).toBe(6);
    });

    it('marcarla manda `exigeUnidad: true` con el motivo y la versión', async () => {
      const m = await montar(null, null, false);
      expect(m.casilla().checked).toBe(false);
      m.casilla().click();
      const c = await m.guardar();
      expect(c).toMatchObject({ exigeUnidad: true, version: 6 });
    });

    it('desmarcarla manda `exigeUnidad: false`', async () => {
      const m = await montar(null, null, true);
      m.casilla().click();
      const c = await m.guardar();
      expect(c.exigeUnidad).toBe(false);
    });

    it('un servidor que no la manda se toma como apagada y guardar no la cambia', async () => {
      const m = await montar(null, null);
      expect(m.casilla().checked).toBe(false);
      const c = await m.guardar();
      expect(Object.keys(c)).not.toContain('exigeUnidad');
    });
  });

  it('una hora escrita a propósito se respeta', async () => {
    const m = await montar(null, null);
    escribir(m.campo(HASTA), '2026-12-05 18:30');
    const c = await m.guardar();
    expect(c.descuentoHasta).toBe(new Date(2026, 11, 5, 18, 30).toISOString());
  });
});

describe('IT-315 F1: la pestaña de condiciones siempre tiene salida (diseno-interfaz §8, L27)', () => {
  afterEach(() => limpiar());

  const condiciones = (version: number, tope: number | null, descuento = 5) => ({
    cliente: {
      listaPrecioId: null,
      descuentoPorcentaje: descuento,
      descuentoDesde: null,
      descuentoHasta: null,
      descuentoTope: tope,
      vendedorId: null,
      version,
    },
    proveedor: null,
  });

  async function abrir() {
    const ctl = configurarConRuta('t-1', {});
    await conSesion(
      ctl,
      ['ter.tercero.consultar', 'ter.tercero.condiciones'].map((permiso) => ({
        permiso,
        limite: null,
      })),
    );
    const f = TestBed.createComponent(TerceroFicha);
    f.detectChanges();
    ctl.expectOne(T).flush(ANA);
    ctl.expectOne(CLASIF).flush(pag([]));
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    boton(el, 'Condiciones')?.click();
    await asentar(f);
    const selectores = async () => {
      ctl
        .match((r) => /listas-precio|usuarios|monedas/.test(r.url))
        .forEach((r) => r.flush(pag([])));
      await asentar(f);
    };
    const guardar = async () => {
      boton(el, 'Guardar condiciones')?.click();
      await asentar(f);
      const dialogo = document.querySelector('.ui-dialogo') as HTMLElement;
      escribir(campoPorEtiqueta(dialogo, 'Motivo'), 'motivo de prueba');
      await asentar(f);
      boton(dialogo, 'Guardar condiciones')?.click();
      await asentar(f);
      return ctl.expectOne(`${T}/condiciones`);
    };
    const campo = (etiqueta: string) => campoPorEtiqueta(el, etiqueta) as HTMLInputElement;
    return { f, ctl, el, selectores, guardar, campo };
  }

  const R409 = { status: 409, statusText: 'Conflict' };
  const OBSOLETA = { codigo: 'core.version_obsoleta' };

  it('si falla la lectura, «Reintentar» la vuelve a pedir', async () => {
    const m = await abrir();
    m.ctl.expectOne(`${T}/condiciones`).flush({}, { status: 500, statusText: 'x' });
    await asentar(m.f);
    boton(m.el, 'Reintentar')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${T}/condiciones`).flush(condiciones(6, null));
    await asentar(m.f);
    await m.selectores();
    expect(m.campo('Descuento (%)').value).toBe('5');
    expect(m.el.querySelector('[data-error]')).toBeNull();
  });

  it('409: relee, conserva lo escrito, toma lo ajeno que no se tocó y guarda con la versión nueva', async () => {
    const m = await abrir();
    m.ctl.expectOne(`${T}/condiciones`).flush(condiciones(6, null));
    await asentar(m.f);
    await m.selectores();
    escribir(m.campo('Descuento (%)'), '8');
    (await m.guardar()).flush(OBSOLETA, R409);
    await asentar(m.f);
    m.ctl.expectOne(`${T}/condiciones`).flush(condiciones(7, 12, 6));
    await asentar(m.f);
    expect(m.campo('Descuento (%)').value).toBe('8');
    expect(m.campo('Tope de descuento (%)').value).toBe('12');
    expect(m.el.querySelector('[data-cambiadas]')?.textContent).toContain('Descuento (%): ahora 6');
    expect(m.el.querySelector('[data-error]')?.textContent).toContain('guarda de nuevo');
    m.ctl.expectNone(`${T}/condiciones`);
    const q = await m.guardar();
    expect(q.request.body.cliente).toMatchObject({
      descuentoPorcentaje: 8,
      descuentoTope: 12,
      version: 7,
    });
    q.flush(condiciones(8, 12, 8));
    await asentar(m.f);
    expect(m.el.querySelector('[data-cambiadas]')).toBeNull();
    expect(m.el.querySelector('[data-error]')).toBeNull();
  });

  it('409 y la relectura falla: lo escrito sigue y «Reintentar» solo vuelve a leer', async () => {
    const m = await abrir();
    m.ctl.expectOne(`${T}/condiciones`).flush(condiciones(6, null));
    await asentar(m.f);
    await m.selectores();
    escribir(m.campo('Descuento (%)'), '8');
    (await m.guardar()).flush(OBSOLETA, R409);
    await asentar(m.f);
    m.ctl.expectOne(`${T}/condiciones`).flush({}, { status: 500, statusText: 'x' });
    await asentar(m.f);
    boton(m.el, 'Reintentar')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${T}/condiciones`);
    expect(q.request.method).toBe('GET');
    q.flush(condiciones(7, 12));
    await asentar(m.f);
    expect(m.campo('Descuento (%)').value).toBe('8');
    expect(m.campo('Tope de descuento (%)').value).toBe('12');
    expect(m.el.querySelector('[data-cambiadas]')).toBeNull();
  });
});
