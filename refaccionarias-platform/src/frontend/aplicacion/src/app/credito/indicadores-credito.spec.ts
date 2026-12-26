import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { FIN } from './datos-de-prueba';
import { IndicadoresCredito, sumarDias } from './indicadores-credito';

/** Indicadores de «Por cobrar» (diseño 2026-12): solo lo que FIN ya cuenta, con el permiso de cada pantalla. */
const CONTEXTO = {
  empresa: { id: 'e-1', nombre: 'Empresa de prueba' },
  sucursal: {
    id: 's-1',
    codigo: 'S1',
    nombre: 'Sucursal de prueba',
    zonaHoraria: 'America/Mexico_City',
  },
};
const lista = (total: number) => ({ datos: [], pagina: 1, tamano: 1, total });

async function llegan(ctl: HttpTestingController, url: string, n = 1) {
  const m: ReturnType<HttpTestingController['match']> = [];
  for (let i = 0; i < 400; i++) {
    m.push(...ctl.match((r) => r.url === url));
    if (m.length >= n) return m;
    await new Promise<void>((ok) => setTimeout(ok, 5));
  }
  throw new Error(`No llegó ${url}`);
}

async function montar(nombres: string[]) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...nombres));
  const f = TestBed.createComponent(IndicadoresCredito);
  document.body.appendChild(f.nativeElement);
  f.detectChanges();
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('sumarDias', () => {
  it('suma días en el calendario, también al cambiar de mes y de año', () => {
    expect(sumarDias('2026-12-23', 7)).toBe('2026-12-30');
    expect(sumarDias('2026-12-28', 7)).toBe('2027-01-04');
    expect(sumarDias('2026-02-25', 7)).toBe('2026-03-04');
  });
});

describe('Indicadores de crédito y cobranza, diseño 2026-12', () => {
  afterEach(() => {
    limpiar();
    document.querySelectorAll('app-indicadores-credito').forEach((e) => e.remove());
  });

  it('con crédito, abonos y por pagar: por cobrar, vencido, por pagar en 7 días y abonos del mes', async () => {
    const m = await montar(['fin.credito.administrar', 'fin.abono.registrar', 'fin.cxp.consultar']);
    (await llegan(m.ctl, `${API}/core/sesiones/contexto`))[0].flush(CONTEXTO);
    const cobrar = await llegan(m.ctl, `${FIN}/por-cobrar`, 2);
    for (const q of cobrar) {
      expect(q.request.params.get('estado')).toBe('abierto');
      q.flush(lista(q.request.params.get('vencidos') === 'true' ? 3 : 14));
    }
    const pagar = (await llegan(m.ctl, `${FIN}/por-pagar`))[0];
    expect(pagar.request.params.get('venceHasta')).toMatch(/^\d{4}-\d{2}-\d{2}$/);
    pagar.flush(lista(2));
    const abonos = (await llegan(m.ctl, `${FIN}/abonos`))[0];
    expect(abonos.request.params.get('desde')).toMatch(/^\d{4}-\d{2}-01$/);
    abonos.flush(lista(26));
    await asentar(m.f);
    const ids = [...m.el.querySelectorAll('[data-indicador]')].map((e) =>
      e.getAttribute('data-indicador'),
    );
    expect(ids).toEqual(['cobrar', 'vencido', 'pagar', 'abonos']);
    expect(m.el.querySelector('[data-indicador="vencido"]')?.textContent).toContain('3');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('solo con abonos no pide los totales de cartera (se consulta un cliente a la vez)', async () => {
    const m = await montar(['fin.abono.registrar']);
    (await llegan(m.ctl, `${API}/core/sesiones/contexto`))[0].flush(CONTEXTO);
    (await llegan(m.ctl, `${FIN}/abonos`))[0].flush(lista(1));
    await asentar(m.f);
    m.ctl.expectNone((r) => r.url === `${FIN}/por-cobrar` || r.url === `${FIN}/por-pagar`);
    expect(
      [...m.el.querySelectorAll('[data-indicador]')].map((e) => e.getAttribute('data-indicador')),
    ).toEqual(['abonos']);
  });
});
