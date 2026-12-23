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

const alta = (mas: object = {}) => ({
  id: 'a-1',
  empresaId: 'e-1',
  sucursalId: 's-1',
  codigo: 'COD-1',
  nombre: 'Pieza ficticia 1',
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
  nota: null,
  chocaCon: [
    { conceptoId: 'k-1', codigo: 'OTRO-1', nombre: 'Otra pieza', por: 'codigo', valor: 'COD-1' },
    { conceptoId: 'k-1', codigo: 'OTRO-1', nombre: 'Otra pieza', por: 'codigoBarras', valor: '75' },
  ],
  creadoEn: '2026-12-13T10:00:00Z',
  version: 1,
  ...mas,
});

async function montar(detalle: object = alta()) {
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
  ctl.expectOne(`${P}/sucursales/estado`).flush({ elementos: [] });
  ctl.expectOne(`${P}/empresas`).flush({ elementos: [] });
  ctl.expectOne((p) => p.url === LISTA).flush({ datos: [alta()], pagina: 1, tamano: 25, total: 1 });
  await listo();
  const q = <T extends HTMLElement>(sel: string) => raiz().querySelector<T>(sel);
  const pulsar = async (sel: string) => {
    q(sel)!.click();
    await listo();
  };
  const escribir = async (sel: string, valor: string) => {
    const i = q<HTMLInputElement>(sel)!;
    i.value = valor;
    i.dispatchEvent(new Event('input'));
    await listo();
  };
  const elegir = async (sel: string, valor: string) => {
    const s = q<HTMLSelectElement>(sel)!;
    s.value = valor;
    s.dispatchEvent(new Event('change'));
    await listo();
  };
  const campo = (etiqueta: string) =>
    Array.from(raiz().querySelectorAll('ui-campo')).find((c) =>
      c.querySelector('label')?.textContent?.trim().startsWith(etiqueta),
    )!;
  const escribirEn = (etiqueta: string, valor: string) =>
    escribir(`#${campo(etiqueta).querySelector('input')!.id}`, valor);
  const enviar = async (sel: string) => {
    q<HTMLFormElement>(sel)!.dispatchEvent(new Event('submit', { cancelable: true }));
    await listo();
  };
  const esc = async (sel: string) => {
    q(sel)!.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await listo();
  };
  const foco = () => raiz().ownerDocument.activeElement;
  await pulsar('[data-detalle]');
  ctl.expectOne(`${LISTA}/a-1`).flush(detalle);
  await listo();
  const abrirAdoptar = async () => {
    await pulsar('[data-adoptar]');
    ctl
      .expectOne((p) => p.url === `${P}/cat/listas-precio`)
      .flush({ datos: [{ id: 'l-1', nombre: 'Mostrador ficticia', activa: true }] });
    ctl
      .expectOne((p) => p.url === `${P}/cat/categorias`)
      .flush({
        datos: [
          { id: 'c-1', nombre: 'Frenos ficticios', padreId: null },
          { id: 'c-2', nombre: 'Motor ficticio', padreId: null },
        ],
      });
    await listo();
  };
  return {
    ctl,
    raiz,
    listo,
    q,
    pulsar,
    escribir,
    elegir,
    escribirEn,
    enviar,
    esc,
    foco,
    abrirAdoptar,
  };
}

describe('Portal: adoptar y unir altas urgentes (IT-815; SPEC-SYN-003 §6; IT-802)', () => {
  it('adoptar solo con la nota manda únicamente la nota (M1: sin campos sin cambio)', async () => {
    const m = await montar();
    await m.abrirAdoptar();
    await m.escribirEn('Nota', 'Se revisó en mostrador');
    await m.enviar('[data-form-adoptar]');
    const c = m.ctl.expectOne(`${LISTA}/a-1/adoptar`);
    expect(c.request.method).toBe('POST');
    expect(c.request.body).toEqual({ nota: 'Se revisó en mostrador' });
    c.flush({ id: 'a-1' });
    await m.listo();
    m.ctl.expectOne(`${LISTA}/a-1`).flush(alta({ revisionEstado: 'adoptado' }));
    m.ctl.expectOne((p) => p.url === LISTA).flush({ datos: [], pagina: 1, tamano: 25, total: 0 });
    await m.listo();
  });

  it('adoptar con nombre, categoría y precio nuevos manda solo esos campos', async () => {
    const m = await montar();
    await m.abrirAdoptar();
    await m.escribirEn('Nombre', 'Balata ficticia corregida');
    await m.elegir('[data-categoria]', 'c-2');
    await m.escribirEn('Precio', '1500.50');
    await m.enviar('[data-form-adoptar]');
    const c = m.ctl.expectOne(`${LISTA}/a-1/adoptar`);
    expect(c.request.body).toEqual({
      nombre: 'Balata ficticia corregida',
      categoriaId: 'c-2',
      precio: { listaPrecioId: 'l-1', importe: 1500.5 },
    });
    expect(Object.keys(c.request.body as object)).not.toContain('codigo');
    c.flush({ id: 'a-1' });
    await m.listo();
    m.ctl.expectOne(`${LISTA}/a-1`).flush(alta({ revisionEstado: 'adoptado' }));
    m.ctl.expectOne((p) => p.url === LISTA).flush({ datos: [], pagina: 1, tamano: 25, total: 0 });
    await m.listo();
    expect(m.q('[data-form-adoptar]')).toBeNull();
    expect(m.q('[data-aviso-resolver]')!.textContent).toContain('La alta se adoptó');
    expect(m.q('[data-adoptar]')).toBeNull();
  });

  it('un precio con coma no se manda ni se convierte: pide punto decimal', async () => {
    const m = await montar();
    await m.abrirAdoptar();
    await m.escribirEn('Precio', '1,5');
    await m.enviar('[data-form-adoptar]');
    m.ctl.expectNone(`${LISTA}/a-1/adoptar`);
    expect(m.raiz().textContent).toContain('punto decimal');
    expect(m.q('input[aria-invalid="true"]')).not.toBeNull();
  });

  it('unir pide confirmación: el primer envío no manda nada (M2) y el segundo sí, con sustitutoId y nota', async () => {
    const m = await montar();
    await m.pulsar('[data-unir]');
    expect(m.raiz().querySelectorAll('[data-sustituto] option').length).toBe(2);
    await m.elegir('[data-sustituto]', 'k-1');
    await m.escribirEn('Nota de la unión', 'Es la misma pieza');
    await m.enviar('[data-form-unir]');
    m.ctl.expectNone(`${LISTA}/a-1/unir`);
    expect(m.q('[data-confirmacion]')!.textContent).toContain('OTRO-1 · Otra pieza');
    expect(m.q('[data-confirmacion]')!.textContent).toContain('no se puede deshacer');
    await m.enviar('[data-form-unir]');
    const c = m.ctl.expectOne(`${LISTA}/a-1/unir`);
    expect(c.request.body).toEqual({ sustitutoId: 'k-1', nota: 'Es la misma pieza' });
    c.flush({ id: 'a-1' });
    await m.listo();
    m.ctl.expectOne(`${LISTA}/a-1`).flush(alta({ revisionEstado: 'unido' }));
    m.ctl.expectOne((p) => p.url === LISTA).flush({ datos: [], pagina: 1, tamano: 25, total: 0 });
    await m.listo();
    expect(m.q('[data-aviso-resolver]')!.textContent).toContain('se unió');
  });

  it('unir exige elegir el concepto y escribir la nota antes de confirmar', async () => {
    const m = await montar();
    await m.pulsar('[data-unir]');
    await m.enviar('[data-form-unir]');
    expect(m.raiz().textContent).toContain('Elige el concepto al que se une');
    expect(m.raiz().textContent).toContain('Escribe una nota');
    expect(m.q('[data-confirmacion]')).toBeNull();
    m.ctl.expectNone(`${LISTA}/a-1/unir`);
  });

  it('sin chocaCon, Unir queda desactivado con su motivo y no abre nada', async () => {
    const m = await montar(alta({ chocaCon: [] }));
    expect(m.q('[data-unir]')!.getAttribute('aria-disabled')).toBe('true');
    expect(m.q('[data-motivo-unir]')!.textContent).toContain('no encontró ningún concepto');
    expect(m.q('[data-unir]')!.getAttribute('aria-describedby')).toBe(
      m.q('[data-motivo-unir]')!.id,
    );
    await m.pulsar('[data-unir]');
    expect(m.q('[data-form-unir]')).toBeNull();
  });

  it('M4: un 409 relee el detalle, avisa y conserva la nota; el panel sigue abierto', async () => {
    const m = await montar();
    await m.abrirAdoptar();
    await m.escribirEn('Nota', 'Nota que no se debe perder');
    await m.enviar('[data-form-adoptar]');
    m.ctl
      .expectOne(`${LISTA}/a-1/adoptar`)
      .flush(
        { codigo: 'cat.concepto.transicion_invalida', mensaje: 'x' },
        { status: 409, statusText: 'x' },
      );
    await m.listo();
    m.ctl.expectOne(`${LISTA}/a-1`).flush(alta({ revisionEstado: 'adoptado' }));
    await m.listo();
    expect(m.q('[data-panel]')).not.toBeNull();
    expect(m.q('[data-aviso-resolver]')!.textContent).toContain('ya se resolvió');
    expect(m.q('[data-aviso-resolver]')!.getAttribute('role')).toBe('alert');
    const nota = m
      .raiz()
      .querySelector<HTMLInputElement>('[data-form-adoptar] ui-campo:last-of-type input')!;
    expect(nota.value).toBe('Nota que no se debe perder');
    expect(m.q('[data-confirmar-adopcion]')!.getAttribute('aria-disabled')).toBe('true');
    expect(m.q('[data-adoptar]')).toBeNull();
  });

  it('un 422 relee el detalle y deja el formulario con lo capturado', async () => {
    const m = await montar();
    await m.abrirAdoptar();
    await m.escribirEn('Código', 'REPETIDO-9');
    await m.enviar('[data-form-adoptar]');
    const c = m.ctl.expectOne(`${LISTA}/a-1/adoptar`);
    expect(c.request.body).toEqual({ codigo: 'REPETIDO-9' });
    c.flush(
      { codigo: 'cat.concepto.codigo_repetido', mensaje: 'x' },
      { status: 422, statusText: 'x' },
    );
    await m.listo();
    m.ctl.expectOne(`${LISTA}/a-1`).flush(alta());
    await m.listo();
    expect(m.q('[data-aviso-resolver]')!.textContent).toContain(
      'Ya hay un concepto con ese código',
    );
    expect(m.q<HTMLInputElement>('[data-form-adoptar] input')!.value).toBe('REPETIDO-9');
    expect(m.q('[data-confirmar-adopcion]')!.getAttribute('aria-disabled')).toBe('false');
  });

  it('M5: Escape en el formulario lo cierra y devuelve el foco a quien lo abrió; Escape en el panel, a «Ver detalle»', async () => {
    const m = await montar();
    await m.abrirAdoptar();
    await m.esc('[data-form-adoptar]');
    await m.listo();
    expect(m.q('[data-form-adoptar]')).toBeNull();
    expect(m.q('[data-panel]')).not.toBeNull();
    expect(m.foco()).toBe(m.q('[data-adoptar]'));
    await m.pulsar('[data-unir]');
    await m.esc('[data-form-unir]');
    await m.listo();
    expect(m.foco()).toBe(m.q('[data-unir]'));
    await m.esc('[data-panel]');
    await m.listo();
    expect(m.q('[data-panel]')).toBeNull();
    expect(m.foco()).toBe(m.q('[data-detalle]'));
  });

  it('sin respuesta del servidor avisa que no se confirmó y no relee', async () => {
    const m = await montar();
    await m.abrirAdoptar();
    await m.enviar('[data-form-adoptar]');
    m.ctl.expectOne(`${LISTA}/a-1/adoptar`).error(new ProgressEvent('error'));
    await m.listo();
    expect(m.q('[data-aviso-resolver]')!.textContent).toContain('No se confirmó si se hizo');
    m.ctl.expectNone(`${LISTA}/a-1`);
  });

  it('un envío en vuelo no se repite', async () => {
    const m = await montar();
    await m.abrirAdoptar();
    await m.enviar('[data-form-adoptar]');
    await m.enviar('[data-form-adoptar]');
    m.ctl.expectOne(`${LISTA}/a-1/adoptar`);
  });

  it('axe sin hallazgos con el formulario de adoptar, el de unir y la confirmación', async () => {
    const m = await montar();
    await m.abrirAdoptar();
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    await m.pulsar('[data-cancelar]');
    await m.pulsar('[data-unir]');
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    await m.elegir('[data-sustituto]', 'k-1');
    await m.escribirEn('Nota de la unión', 'Misma pieza');
    await m.enviar('[data-form-unir]');
    expect(await violacionesAxe(m.raiz())).toEqual([]);
  });
});
