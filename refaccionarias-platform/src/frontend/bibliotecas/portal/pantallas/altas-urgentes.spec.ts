import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { interceptorDelPortal } from '../portal.interceptor';
import { rutasDelPortal } from '../portal.rutas';
import { SesionDelPortal } from '../sesion-del-portal';

const P = '/api/v1/portal';
const LISTA = `${P}/cat/altas-urgentes`;

const alta = (id: string, mas: object = {}) => ({
  id,
  empresaId: 'e-1',
  sucursalId: 's-1',
  codigo: 'COD-' + id,
  nombre: 'Pieza ficticia ' + id,
  categoriaId: 'c-1',
  categoriaNombre: 'Frenos ficticios',
  estado: 'activo',
  revisionEstado: 'por_revisar',
  revisionMotivo: 'codigo_repetido',
  precio: {
    id: 'p-1',
    listaPrecioId: 'l-1',
    importe: 1234.56,
    vigenteDesde: '2026-12-14T16:00:00Z',
  },
  nota: 'Nota ficticia del alta',
  chocaCon: [
    {
      conceptoId: 'k-1',
      codigo: 'OTRO-1',
      nombre: 'Otra pieza',
      por: 'codigoBarras',
      valor: '7501234',
    },
  ],
  creadoEn: '2026-12-13T10:00:00Z',
  version: 1,
  ...mas,
});

const pagina = (datos: object[], total = datos.length) => ({ datos, pagina: 1, tamano: 25, total });

async function montar() {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(withInterceptors([interceptorDelPortal])),
      provideHttpClientTesting(),
      provideRouter([{ path: 'portal', children: rutasDelPortal }]),
    ],
  });
  const sesion = TestBed.inject(SesionDelPortal);
  sesion.entro('marca-uno');
  sesion.completo('marca-dos');
  const harness = await RouterTestingHarness.create('/portal/altas-urgentes');
  const ctl = TestBed.inject(HttpTestingController);
  const raiz = (): HTMLElement => harness.fixture.nativeElement;
  const listo = async () => {
    for (let i = 0; i < 4; i++) {
      await new Promise((r) => setTimeout(r));
      harness.fixture.detectChanges();
    }
    await harness.fixture.whenStable();
  };
  await listo();
  const elegir = async (id: string, valor: string) => {
    const s = raiz().querySelector<HTMLSelectElement>(`#${id}`)!;
    s.value = valor;
    s.dispatchEvent(new Event('change'));
    await listo();
  };
  const q = <T extends HTMLElement>(sel: string) => raiz().querySelector<T>(sel);
  const pulsar = async (sel: string) => {
    q(sel)!.click();
    await listo();
  };
  const lista = () => ctl.expectOne((p) => p.url === LISTA);
  const foco = () => raiz().ownerDocument.activeElement;
  return { ctl, raiz, listo, elegir, q, pulsar, lista, foco };
}

async function abrir(datos: object[] = [alta('a-1')], total?: number) {
  const m = await montar();
  m.ctl
    .expectOne(`${P}/sucursales/estado`)
    .flush({ elementos: [{ sucursalId: 's-1', nombre: 'Norte Ficticia' }] });
  m.ctl.expectOne(`${P}/empresas`).flush({
    elementos: [
      {
        id: 'e-1',
        organizacionId: 'o',
        razonSocial: 'Empresa Ficticia',
        identificadorFiscal: 'X',
        moneda: 'MXN',
        zonaHoraria: 'z',
        preciosConImpuesto: false,
        activo: true,
        version: 1,
      },
    ],
  });
  m.lista().flush(pagina(datos, total));
  await m.listo();
  return m;
}

describe('Portal: altas urgentes (IT-689; SPEC-SYN-003 §6)', () => {
  it('lista: sucursal, código, nombre, categoría, precio con vigencia, motivo y fecha; menú; axe; mutación 7 (lee datos)', async () => {
    const m = await abrir();
    const fila = m.q('[data-alta]')!;
    for (const t of [
      'Norte Ficticia',
      'COD-a-1',
      'Pieza ficticia a-1',
      'Frenos ficticios',
      '1,234.56',
      '14/12/26',
      'Código repetido',
      '13/12/26',
      'Por revisar',
    ])
      expect(fila.textContent).toContain(t);
    expect(m.q('a[href="/portal/altas-urgentes"]')).not.toBeNull();
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    m.ctl.verify();
  });

  it('IT-815: Adoptar y Unir aparecen en el detalle solo con la alta por revisar (M3)', async () => {
    const m = await abrir();
    await m.pulsar('[data-detalle]');
    m.ctl.expectOne(`${LISTA}/a-1`).flush(alta('a-1'));
    await m.listo();
    expect(m.q('[data-adoptar]')).not.toBeNull();
    expect(m.q('[data-unir]')).not.toBeNull();
    expect(m.q('[data-resolver-lista]')).toBeNull();
    await m.pulsar('[data-cerrar]');
    await m.pulsar('[data-detalle]');
    m.ctl.expectOne(`${LISTA}/a-1`).flush(alta('a-1', { revisionEstado: 'adoptado' }));
    await m.listo();
    expect(m.q('[data-adoptar]')).toBeNull();
    expect(m.q('[data-unir]')).toBeNull();
  });

  it('vacío, y consultar de nuevo manda el foco a Actualizar', async () => {
    const m = await abrir([]);
    expect(m.raiz().textContent).toContain('No hay altas urgentes por revisar');
    await m.pulsar('ui-estado-vacio button');
    expect(m.foco()).toBe(m.q('[data-actualizar]'));
    m.lista().flush(pagina([]));
  });

  it('mutación 4: un 403 de la lista es falta de permiso, nunca lista vacía', async () => {
    const m = await montar();
    m.ctl.expectOne(`${P}/sucursales/estado`).flush({ elementos: [] });
    m.ctl.expectOne(`${P}/empresas`).flush({ elementos: [] });
    m.lista().flush(
      { codigo: 'core.permiso.denegado', mensaje: 'x' },
      { status: 403, statusText: 'x' },
    );
    await m.listo();
    expect(m.raiz().textContent).toContain('No tienes permiso para ver esta lista');
    expect(m.raiz().textContent).not.toContain('No hay altas urgentes por revisar');
    expect(m.q('[role="alert"]')).not.toBeNull();
  });

  it('filtros: etiquetas, un filtro vacío no se envía, uno elegido sí; cambiar filtro vuelve a la página 1 (mutación 3)', async () => {
    const m = await abrir([alta('a-1')], 60);
    for (const [id, texto] of [
      ['portal-altas-empresa', 'Empresa'],
      ['portal-altas-sucursal', 'Sucursal'],
      ['portal-altas-motivo', 'Motivo'],
    ])
      expect(m.q(`label[for="${id}"]`)!.textContent).toBe(texto);
    expect(m.q('[data-conteo]')!.textContent).toContain('1 de 3');
    await m.pulsar('[data-siguiente]');
    let c = m.lista();
    expect(c.request.params.get('pagina')).toBe('2');
    expect(c.request.params.has('empresaId')).toBe(false);
    c.flush({ datos: [alta('a-2')], pagina: 2, tamano: 25, total: 60 });
    await m.listo();
    expect(m.q('[data-conteo]')!.textContent).toContain('2 de 3');
    await m.elegir('portal-altas-empresa', 'e-1');
    c = m.lista();
    expect(c.request.params.get('pagina')).toBe('1');
    expect(c.request.params.get('empresaId')).toBe('e-1');
    expect(c.request.params.has('sucursalId')).toBe(false);
    c.flush(pagina([alta('a-1')], 60));
    await m.listo();
    await m.elegir('portal-altas-motivo', 'codigo_repetido');
    c = m.lista();
    expect(c.request.params.get('motivo')).toBe('codigo_repetido');
    expect(c.request.params.get('pagina')).toBe('1');
    c.flush(pagina([]));
    await m.listo();
    await m.elegir('portal-altas-empresa', '');
    c = m.lista();
    expect(c.request.params.has('empresaId')).toBe(false);
    c.flush(pagina([]));
  });

  it('páginas: en la primera «Anterior» no pide; en la última «Siguiente» no pide', async () => {
    const m = await abrir([alta('a-1')], 30);
    await m.pulsar('[data-anterior]');
    m.ctl.expectNone((p) => p.url === LISTA);
    await m.pulsar('[data-siguiente]');
    m.lista().flush({ datos: [alta('a-2')], pagina: 2, tamano: 25, total: 30 });
    await m.listo();
    await m.pulsar('[data-siguiente]');
    m.ctl.expectNone((p) => p.url === LISTA);
  });

  it('detalle: nota, choque por código de barras, estado; foco al panel y de vuelta a la fila; axe', async () => {
    const m = await abrir();
    await m.pulsar('[data-detalle]');
    m.ctl.expectOne(`${LISTA}/a-1`).flush(alta('a-1'));
    await m.listo();
    const panel = m.q('[data-panel]')!;
    for (const t of [
      'Nota ficticia del alta',
      'OTRO-1',
      'Otra pieza',
      'Código de barras',
      '7501234',
      'Por revisar',
    ])
      expect(panel.textContent).toContain(t);
    expect(m.foco()).toBe(m.q('[data-titulo-panel]'));
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    await m.pulsar('[data-cerrar]');
    await m.listo();
    expect(m.q('[data-panel]')).toBeNull();
    expect(m.foco()).toBe(m.q('[data-detalle]'));
  });

  it('mutación 1: sin costoReferencia no hay renglón, ni 0 ni guion; con él, sí', async () => {
    const m = await abrir();
    await m.pulsar('[data-detalle]');
    m.ctl.expectOne(`${LISTA}/a-1`).flush(alta('a-1'));
    await m.listo();
    expect(m.q('[data-costo]')).toBeNull();
    expect(m.raiz().textContent).not.toContain('Costo de referencia');
    await m.pulsar('[data-cerrar]');
    await m.pulsar('[data-detalle]');
    m.ctl.expectOne(`${LISTA}/a-1`).flush(alta('a-1', { costoReferencia: 417.63 }));
    await m.listo();
    expect(m.q('[data-costo]')!.textContent).toContain('Costo de referencia');
    expect(m.q('[data-costo]')!.textContent).toContain('417.63');
  });

  it('un costo de cero que sí viene se muestra', async () => {
    const m = await abrir();
    await m.pulsar('[data-detalle]');
    m.ctl.expectOne(`${LISTA}/a-1`).flush(alta('a-1', { costoReferencia: 0 }));
    await m.listo();
    expect(m.q('[data-costo]')!.textContent).toContain('0.00');
  });

  it('detalle 404: «Ya no existe o no está a su alcance»', async () => {
    const m = await abrir();
    await m.pulsar('[data-detalle]');
    m.ctl
      .expectOne(`${LISTA}/a-1`)
      .flush({ codigo: 'core.no_existe', mensaje: 'x' }, { status: 404, statusText: 'x' });
    await m.listo();
    expect(m.q('[data-aviso-detalle]')!.textContent).toContain(
      'Ya no existe o no está a su alcance',
    );
    expect(m.q('[data-aviso-detalle]')!.getAttribute('role')).toBe('alert');
  });

  it('mutación 5: el aviso de error tiene role alert y cada filtro su etiqueta', async () => {
    const m = await montar();
    m.ctl.expectOne(`${P}/sucursales/estado`).flush({ elementos: [] });
    m.ctl.expectOne(`${P}/empresas`).flush({ elementos: [] });
    m.lista().flush({ mensaje: 'x' }, { status: 500, statusText: 'x' });
    await m.listo();
    expect(m.q('ui-estado-vacio[role="alert"]')).not.toBeNull();
    expect(m.raiz().querySelectorAll('label[for^="portal-altas-"]').length).toBe(3);
  });
});
