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

  async function montar(descuentoDesde: string | null, descuentoHasta: string | null) {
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
    return { campo, guardar };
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

  it('una hora escrita a propósito se respeta', async () => {
    const m = await montar(null, null);
    escribir(m.campo(HASTA), '2026-12-05 18:30');
    const c = await m.guardar();
    expect(c.descuentoHasta).toBe(new Date(2026, 11, 5, 18, 30).toISOString());
  });
});
