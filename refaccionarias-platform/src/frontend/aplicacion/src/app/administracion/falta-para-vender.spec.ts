import { TestBed } from '@angular/core/testing';
import { API, asentar, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { CambiosDeConfiguracion, FaltaParaVender } from './falta-para-vender';

const pag = (datos: object[], total = datos.length) => ({ datos, pagina: 1, tamano: 1, total });
const parametro = (codigo: string, valorEfectivo: string) => ({
  codigo,
  modulo: 'ven',
  descripcion: 'x',
  tipo: 'texto',
  nivelesPermitidos: ['empresa'],
  valorPorOmision: '',
  valorEfectivo,
  nivelEfectivo: 'omision',
  valores: [],
});

async function montar(permisos: readonly { permiso: string; limite: null }[]) {
  const ctl = configurar();
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(FaltaParaVender);
  f.detectChanges();
  return { f, ctl };
}
const responder = async (
  f: Awaited<ReturnType<typeof montar>>['f'],
  ctl: Awaited<ReturnType<typeof montar>>['ctl'],
  parametros: object[],
  formas: number,
  cajas: number,
) => {
  ctl
    .expectOne((r) => r.url === `${API}/core/parametros` && r.params.get('modulo') === 'ven')
    .flush(pag(parametros));
  ctl.expectOne((r) => r.url === `${API}/core/catalogos/formas-pago`).flush(pag([], formas));
  ctl.expectOne((r) => r.url === `${API}/pos/cajas`).flush(pag([], cajas));
  await asentar(f);
};

describe('Aviso «Falta para poder vender» (IT-062, punto 5; SPEC-CORE-002)', () => {
  afterEach(() => limpiar());

  it('con permiso de parámetros dice qué falta, con enlaces y sin nombres internos', async () => {
    const { f, ctl } = await montar([{ permiso: 'core.parametro.editar', limite: null }]);
    await responder(
      f,
      ctl,
      [parametro('ven.almacen_venta', ''), parametro('ven.lista_precio_por_omision', '')],
      0,
      0,
    );
    const el = f.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Falta para poder vender');
    for (const c of ['almacen', 'lista', 'formas-pago', 'caja'])
      expect(el.querySelector(`[data-falta="${c}"] a`)).not.toBeNull();
    expect(el.textContent).not.toContain('ven.almacen_venta');
    expect(el.textContent).not.toContain('ven.lista_precio_por_omision');
  });

  it('con todo preparado no avisa nada', async () => {
    const { f, ctl } = await montar([{ permiso: 'core.parametro.editar', limite: null }]);
    await responder(
      f,
      ctl,
      [parametro('ven.almacen_venta', 'a-1'), parametro('ven.lista_precio_por_omision', 'l-1')],
      1,
      1,
    );
    expect((f.nativeElement as HTMLElement).querySelector('[data-falta-para-vender]')).toBeNull();
  });

  it('tras guardar un cambio vuelve a revisar y el aviso desaparece', async () => {
    const { f, ctl } = await montar([{ permiso: 'core.parametro.editar', limite: null }]);
    await responder(f, ctl, [parametro('ven.almacen_venta', '')], 1, 1);
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('[data-falta="almacen"]')).not.toBeNull();
    TestBed.inject(CambiosDeConfiguracion).avisar();
    f.detectChanges();
    await asentar(f);
    await responder(f, ctl, [parametro('ven.almacen_venta', 'a-1')], 1, 1);
    expect(el.querySelector('[data-falta-para-vender]')).toBeNull();
  });

  it('sin permiso de parámetros no pregunta ni avisa', async () => {
    const { f, ctl } = await montar([{ permiso: 'core.usuario.ver', limite: null }]);
    await asentar(f);
    ctl.expectNone(() => true);
    expect((f.nativeElement as HTMLElement).querySelector('[data-falta-para-vender]')).toBeNull();
  });
});
