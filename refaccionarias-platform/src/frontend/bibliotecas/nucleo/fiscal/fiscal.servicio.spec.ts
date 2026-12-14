import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '../configuracion/entorno';
import { errorDeCampo } from './fiscal.mensajes';
import { FiscalServicio } from './fiscal.servicio';

const F = '/api/v1/fis';

describe('Cliente de configuración de FIS (IT-068; SPEC-FIS-001 §6.1 punto 6)', () => {
  let api: FiscalServicio;
  let ctl: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        { provide: ENTORNO, useValue: { urlApi: '/api/v1' } },
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    api = TestBed.inject(FiscalServicio);
    ctl = TestBed.inject(HttpTestingController);
  });
  afterEach(() => ctl.verify());

  it('SPEC-FIS-001 §6.1 P2: el PDF del comprobante va por su ruta y como blob', () => {
    void api.descargarPdf('c-1');
    const r = ctl.expectOne(`${F}/comprobantes/c-1/pdf`);
    expect(r.request.method).toBe('GET');
    expect(r.request.responseType).toBe('blob');
    r.flush(new Blob(['%PDF-']));
  });

  it('las lecturas usan las rutas del contrato', () => {
    void api.obtenerPreparacion();
    void api.obtenerEmisor();
    void api.obtenerSucursal();
    void api.listarCertificados();
    void api.resumenDeCatalogos();
    void api.listarClaves();
    void api.listarClavesFaltantes();
    void api.listarUnidades();
    void api.listarImpuestos();
    void api.listarFormasDePago();
    void api.obtenerReceptor('t/1');
    for (const ruta of [
      'preparacion',
      'emisor',
      'sucursal',
      'emisor/certificados',
      'catalogos',
      'claves-concepto',
      'claves-concepto/faltantes',
      'unidades',
      'impuestos',
      'formas-pago',
      'receptores/t%2F1',
    ]) {
      expect(ctl.expectOne(`${F}/${ruta}`).request.method).toBe('GET');
    }
  });

  it('la búsqueda en un catálogo manda texto, vigencia y página', () => {
    void api.buscarEnCatalogo('c_ClaveUnidad', {
      q: 'pieza',
      vigenteEn: '2026-12-03',
      pagina: 1,
      tamano: 20,
    });
    ctl.expectOne(`${F}/catalogos/c_ClaveUnidad?pagina=1&tamano=20&q=pieza&vigenteEn=2026-12-03`);
  });

  it('cada escritura lleva su método, su cuerpo exacto y la clave de idempotencia', () => {
    void api.guardarEmisor(
      {
        rfc: 'AAA010101AAA',
        nombre: 'EMPRESA FICTICIA',
        regimenFiscal: 'R-1',
        ambiente: 'pruebas',
      },
      'k1',
    );
    void api.guardarSucursal(
      { codigoPostal: '00000', zonaHoraria: 'Zona/Prueba', version: 2 },
      'k2',
    );
    void api.guardarUnidad({ unidadClave: 'PZA', claveUnidad: 'U-1' }, 'k3');
    void api.retirarCertificado('c-1', 4, 'k4');
    const esperado = [
      [
        'PUT',
        'emisor',
        'k1',
        {
          rfc: 'AAA010101AAA',
          nombre: 'EMPRESA FICTICIA',
          regimenFiscal: 'R-1',
          ambiente: 'pruebas',
        },
      ],
      ['PUT', 'sucursal', 'k2', { codigoPostal: '00000', zonaHoraria: 'Zona/Prueba', version: 2 }],
      ['PUT', 'unidades', 'k3', { unidadClave: 'PZA', claveUnidad: 'U-1' }],
      ['POST', 'emisor/certificados/c-1/retirar', 'k4', { version: 4 }],
    ] as const;
    for (const [metodo, ruta, clave, cuerpo] of esperado) {
      const p = ctl.expectOne(`${F}/${ruta}`).request;
      expect(p.method).toBe(metodo);
      expect(p.headers.get('Idempotency-Key')).toBe(clave);
      expect(p.body).toEqual(cuerpo);
    }
  });

  it('el certificado va en un multipart con cer, key, contrasena y esDeSello; nada en la dirección', () => {
    void api.subirCertificado(
      {
        cer: new File(['c'], 'prueba.cer'),
        key: new File(['k'], 'prueba.key'),
        contrasena: 'secreto-ficticio',
        esDeSello: true,
      },
      'k5',
    );
    const p = ctl.expectOne(`${F}/emisor/certificados`).request;
    const forma = p.body as FormData;
    expect(p.method).toBe('POST');
    expect([...forma.keys()]).toEqual(['cer', 'key', 'contrasena', 'esDeSello']);
    expect(forma.get('contrasena')).toBe('secreto-ficticio');
    expect(forma.get('esDeSello')).toBe('true');
    expect(p.urlWithParams).not.toContain('secreto');
  });

  it('AC-V2-11: el consolidado va por su ruta con su cuerpo exacto y la clave; 201 y 200 yaExistia se unifican', async () => {
    const cuerpo = {
      comprobanteId: 'cc-1',
      clienteId: 'cli-1',
      documentoIds: ['d-2', 'd-1'],
      usoCfdi: 'U-1',
      formaPago: 'P-1',
    };
    const nuevo = api.consolidar(cuerpo, 'k7');
    const p = ctl.expectOne(`${F}/comprobantes/consolidado`);
    expect(p.request.method).toBe('POST');
    expect(p.request.headers.get('Idempotency-Key')).toBe('k7');
    expect(p.request.body).toEqual(cuerpo);
    p.flush({ id: 'cc-1', estado: 'pendiente' }, { status: 201, statusText: 'Created' });
    expect(await nuevo).toEqual({
      ok: true,
      valor: { yaExistia: false, comprobante: { id: 'cc-1', estado: 'pendiente' } },
    });
    const repetido = api.consolidar(cuerpo, 'k7');
    ctl
      .expectOne(`${F}/comprobantes/consolidado`)
      .flush({ yaExistia: true, comprobante: { id: 'cc-1', estado: 'timbrado' } });
    expect(await repetido).toEqual({
      ok: true,
      valor: { yaExistia: true, comprobante: { id: 'cc-1', estado: 'timbrado' } },
    });
  });

  it('FR-FIS-012: otro cliente trae su documentoId al nivel del error y su texto propio', async () => {
    const p = api.consolidar(
      { comprobanteId: 'cc-2', clienteId: 'cli-1', documentoIds: ['d-9'], usoCfdi: 'U-1' },
      'k8',
    );
    ctl
      .expectOne(`${F}/comprobantes/consolidado`)
      .flush(
        { codigo: 'fis.documento.otro_cliente', mensaje: 'interno', documentoId: 'd-9' },
        { status: 422, statusText: 'x' },
      );
    const r = await p;
    expect(r.ok).toBe(false);
    if (r.ok) return;
    expect(r.error.codigo).toBe('fis.documento.otro_cliente');
    expect(r.error.mensaje).toContain('otro cliente');
    expect(r.error.cuerpo?.['documentoId']).toBe('d-9');
  });

  it('traduce el código del contrato y entrega el error de cada campo', async () => {
    const p = api.guardarSucursal({ codigoPostal: '1', zonaHoraria: 'x' }, 'k6');
    ctl.expectOne(`${F}/sucursal`).flush(
      {
        codigo: 'fis.catalogo.no_cargado',
        mensaje: 'interno',
        detalle: [{ campo: 'codigoPostal', mensaje: 'Son cinco dígitos.' }],
      },
      { status: 422, statusText: 'x' },
    );
    const r = await p;
    expect(r.ok).toBe(false);
    if (r.ok) return;
    expect(r.error.mensaje).toContain('catálogos del SAT no están cargados');
    expect(errorDeCampo(r.error, 'codigoPostal')).toBe('Son cinco dígitos.');
    expect(errorDeCampo(r.error, 'zonaHoraria')).toBeNull();
  });
});
