function alpineBaoCaoChiSoCD45() {
    const currentYear = new Date().getFullYear();

    return {
        isLoading: false,
        isAdmin: false,
        warningMsg: '',
        cities: [],
        nhoms: [],
        rows: [],
        breakdowns: [],
        expandedCodes: ['MTCT1.1', 'MTCT1.2'],
        mtct12AgeFilter: 'ALL',
        yearOptions: [2025, 2026, 2027, 2028],

        projectProvinces: [
            { code: 'HNO', name: 'Hà Nội' },
            { code: 'HPG', name: 'Hải Phòng' },
            { code: 'HCM', name: 'TP. Hồ Chí Minh' },
            { code: 'NAN', name: 'Nghệ An' },
            { code: 'NBI', name: 'Ninh Bình' },
            { code: 'HYE', name: 'Thái Bình (Hưng Yên)' }
        ],

        ageGroups5: ['18-24', '25-35', '36-45', '46-55', '56+'],

        mtct13Intervs: [
            { code: 'COMM', label: '1/ Truyền thông' },
            { code: 'COUNS', label: '2/ Tư vấn cá nhân (+ Chữa lành)' },
            { code: 'REF', label: '3/ Chuyển gửi' },
            { code: 'ADH', label: '4/ Hỗ trợ tuân thủ' }
        ],

        filters: {
            periodType: '12T',
            nam: currentYear >= 2025 && currentYear <= 2028 ? currentYear : 2026,
            halfYear: new Date().getMonth() < 6 ? 'H1' : 'H2',
            fromDate: '',
            toDate: '',
            cityMode: 'NEW34',
            maTinh: '',
            maNhom: '',
            isCumulative: true
        },

        viewOptions: {
            portalOrder: true,
            ratioMode: 'compact',
            showNA: false,
            showMetaCols: false,
            kq31Mode: 'LUOT',
            kq32Mode: 'LUOT'
        },

        drillDown: {
            isLoading: false,
            title: '',
            chiTieuCode: '',
            doiTuong: null,
            gioiTinh: null,
            nhomTuoi: null,
            prov6: null,
            subType: null,
            searchText: '',
            items: []
        },

        configModal: {
            isLoading: false,
            isSaving: false,
            nam: currentYear >= 2025 && currentYear <= 2028 ? currentYear : 2026,
            maKy: '12T',
            items: []
        },

        init() {
            const self = this;
            if (!this.yearOptions.includes(currentYear)) {
                this.yearOptions.push(currentYear);
                this.yearOptions.sort((a, b) => a - b);
            }
            this.onPeriodChange(false);
            this.loadFilterData().then(() => {
                self.search();
            });
        },

        get genderCols() {
            const khac = { key: 'KHAC', label: this.viewOptions.portalOrder ? 'Khác (Autre)' : 'Khác', shortLabel: 'Khác', field: 'Khac', gtId: 3 };
            const nu = { key: 'NU', label: this.viewOptions.portalOrder ? 'Nữ (Female)' : 'Nữ', shortLabel: 'Nữ', field: 'Nu', gtId: 2 };
            const nam = { key: 'NAM', label: this.viewOptions.portalOrder ? 'Nam (Male)' : 'Nam', shortLabel: 'Nam', field: 'Nam', gtId: 1 };
            return this.viewOptions.portalOrder ? [khac, nu, nam] : [nam, nu, khac];
        },

        get breakdownGenderCols() {
            const cols = [...this.genderCols];
            if (this.viewOptions.showNA) {
                cols.push({ key: 'NA', label: 'N/A', shortLabel: 'N/A', field: 'GioiNA', gtId: 9 });
            }
            return cols;
        },

        get visibleAgeGroups() {
            return this.viewOptions.showNA ? [...this.ageGroups5, 'N/A'] : this.ageGroups5;
        },

        get filteredMtct12Ages() {
            if (this.mtct12AgeFilter === 'ALL') return this.visibleAgeGroups;
            return [this.mtct12AgeFilter];
        },

        get filteredNhoms() {
            if (!this.filters.maTinh) return this.nhoms;
            const city = this.cities.find(c => c.CityCode === this.filters.maTinh);
            const allowedOldCodes = city && Array.isArray(city.OldCodes) ? city.OldCodes : [this.filters.maTinh];
            return this.nhoms.filter(n => n.city_code && allowedOldCodes.includes(n.city_code.trim()));
        },

        get visibleRows() {
            // Bảng chính v2.0 ẩn các dòng SUB cũ (Tử/Mẫu) vì đã hiển thị ngay trên ô & trong Panel Breakdown
            return this.rows.filter(r => r.RowType !== 'SUB');
        },

        get kpiCards() {
            const defs = [
                { Code: 'MTCT1.1', Title: 'Nâng cao nhận thức SKTT (F2 / F1)' },
                { Code: 'MTCT1.2', Title: 'Sàng lọc SKTT (QST / F1)' },
                { Code: 'MTCT1.3', Title: 'KH nhận ≥1 can thiệp CBO' },
                { Code: 'MTCT1.4', Title: 'QST(+) chuyển gửi khám F6' },
                { Code: 'MTCT1.5', Title: 'SKTT cải thiện (F5)' }
            ];
            return defs.map(def => {
                const row = this.rows.find(r => r.Code === def.Code);
                if (!row) return { Code: def.Code, Title: def.Title, PctText: '-', RatioText: '' };
                if (row.RowType === 'PCT') {
                    const num = row.Tong || 0;
                    const den = row.Denom_Tong || 0;
                    const pct = den > 0 ? ((num / den) * 100).toFixed(1) + '%' : '0.0%';
                    return {
                        Code: def.Code,
                        Title: def.Title,
                        PctText: pct,
                        RatioText: `${num.toLocaleString('vi-VN')} / ${den.toLocaleString('vi-VN')}`
                    };
                }
                const qstRow = this.rows.find(r => r.Code === 'MTCT1.2');
                const val = row.Tong != null ? row.Tong : 0;
                return {
                    Code: def.Code,
                    Title: def.Title,
                    PctText: val.toLocaleString('vi-VN'),
                    RatioText: qstRow && qstRow.Tong ? `Trên ${qstRow.Tong.toLocaleString('vi-VN')} QST` : 'Số người (KH)'
                };
            });
        },

        get nonMatrixConfigItems() {
            const keepCodes = ['MTCT-KQ5.1', 'MTCT-KQ5.2', 'MTCT-KQ5.3', 'MTCT1.2', 'MTCT-KQ1.1'];
            return (this.configModal.items || []).filter(c =>
                c.CHI_SO_CODE !== 'MTCT-KQ1.3' &&
                c.MA_THAM_SO !== 'CFG_KQ1_3' &&
                !String(c.MA_THAM_SO || '').startsWith('CFG_KQ5_2_') &&
                keepCodes.includes(c.CHI_SO_CODE)
            );
        },

        get filteredDrillDown() {
            const q = (this.drillDown.searchText || '').trim().toLowerCase();
            if (!q) return this.drillDown.items;
            return this.drillDown.items.filter(d =>
                (d.RECORD_ID && d.RECORD_ID.toLowerCase().includes(q)) ||
                (d.TEN_TINH && d.TEN_TINH.toLowerCase().includes(q)) ||
                (d.TEN_NHOM && d.TEN_NHOM.toLowerCase().includes(q)) ||
                (d.TEN_TCV && d.TEN_TCV.toLowerCase().includes(q)) ||
                (d.DOI_TUONG_TEXT && d.DOI_TUONG_TEXT.toLowerCase().includes(q)) ||
                (d.CHI_TIET && d.CHI_TIET.toLowerCase().includes(q))
            );
        },

        tableColSpan() {
            return 8 + (this.viewOptions.showMetaCols ? 2 : 0);
        },

        rowClass(item) {
            if (!item) return '';
            if (item.RowType === 'SEC') return 'row-sec';
            if (item.RowType === 'PCT') return 'row-pct';
            if (item.RowType === 'ORG' || item.RowType === 'TCV') return 'row-org';
            return 'row-main';
        },

        breakdownKind(code) {
            const map = {
                'MTCT1.1': 'AGE_GENDER_PCT',
                'MTCT1.4': 'AGE_GENDER_PCT',
                'MTCT1.5': 'AGE_GENDER_PCT',
                'MTCT1.2': 'PROV_AGE_GENDER_PCT',
                'MTCT1.3': 'AGE_INTERV_GENDER',
                'MTCT-KQ1.1': 'PROV_ONLY',
                'MTCT-KQ2.2': 'PROV_ONLY',
                'MTCT-KQ4.1': 'PROV_ONLY',
                'MTCT-KQ1.3': 'PROV_GENDER',
                'MTCT-KQ3.1': 'KQ31_INTERV',
                'MTCT-KQ3.2': 'KQ32_HEALING',
                'MTCT-KQ4.2': 'AGE_GENDER_NUM',
                'MTCT-KQ4.3': 'AGE_GENDER_NUM',
                'MTCT-KQ4.4': 'AGE_GENDER_NUM'
            };
            return map[code] || 'NONE';
        },

        breakdownSubtitle(code) {
            const labels = {
                'MTCT1.1': '5 Tuổi × Giới (% + Tử/Mẫu)',
                'MTCT1.2': '6 Tỉnh × 5 Tuổi × Giới',
                'MTCT1.3': '5 Tuổi × 4 Can thiệp × Giới',
                'MTCT1.4': '5 Tuổi × Giới (% + Tử/Mẫu)',
                'MTCT1.5': '5 Tuổi × Giới (% + Tử/Mẫu)',
                'MTCT-KQ1.1': '6 Tỉnh',
                'MTCT-KQ1.2': 'Theo Giới (bảng chính)',
                'MTCT-KQ1.3': '6 Tỉnh × Giới',
                'MTCT-KQ2.1': 'Theo Giới (bảng chính)',
                'MTCT-KQ2.2': '6 Tỉnh',
                'MTCT-KQ3.1': '5 Loại can thiệp × Giới',
                'MTCT-KQ3.2': 'Giới × 3 Chữa lành',
                'MTCT-KQ4.1': '6 Tỉnh',
                'MTCT-KQ4.2': '5 Tuổi × Giới (Người)',
                'MTCT-KQ4.3': '5 Tuổi × Giới (Người)',
                'MTCT-KQ4.4': '5 Tuổi × Giới (Người)'
            };
            return labels[code] || '';
        },

        hasBreakdown(code) {
            return this.breakdownKind(code) !== 'NONE';
        },

        isExpanded(code) {
            return this.expandedCodes.includes(code);
        },

        toggleExpand(code) {
            const idx = this.expandedCodes.indexOf(code);
            if (idx >= 0) this.expandedCodes.splice(idx, 1);
            else this.expandedCodes.push(code);
        },

        expandAll() {
            const all = this.visibleRows
                .filter(r => r.RowType !== 'SEC' && this.hasBreakdown(r.Code))
                .map(r => r.Code);
            this.expandedCodes = all;
        },

        collapseAll() {
            this.expandedCodes = [];
        },

        ageCodeOf(label) {
            const m = { '18-24': 1, '25-35': 2, '36-45': 3, '46-55': 4, '56+': 5, 'N/A': 9 };
            return m[label] || null;
        },

        getBreakdownByCode(code) {
            return (this.breakdowns || []).filter(b => b.ChiSoCode === code);
        },

        getAgeGenderRows(code) {
            const list = this.getBreakdownByCode(code);
            const allowed = this.visibleAgeGroups;
            return list.filter(b => allowed.includes(b.AgeGroup));
        },

        getMtct12Cell(provCode, ageLabel, field) {
            const row = (this.breakdowns || []).find(b =>
                b.ChiSoCode === 'MTCT1.2' && b.ProvinceCode === provCode && b.AgeGroup === ageLabel
            );
            return row ? (row[field] || 0) : 0;
        },

        getMtct12ProvTotal(provCode, field) {
            const ages = this.filteredMtct12Ages;
            return (this.breakdowns || [])
                .filter(b => b.ChiSoCode === 'MTCT1.2' && b.ProvinceCode === provCode && ages.includes(b.AgeGroup))
                .reduce((s, r) => s + (r[field] || 0), 0);
        },

        getMtct12ColTotal(ageLabel, field) {
            return (this.breakdowns || [])
                .filter(b => b.ChiSoCode === 'MTCT1.2' && b.AgeGroup === ageLabel)
                .reduce((s, r) => s + (r[field] || 0), 0);
        },

        getMtct12GrandTotal(field) {
            const ages = this.filteredMtct12Ages;
            return (this.breakdowns || [])
                .filter(b => b.ChiSoCode === 'MTCT1.2' && ages.includes(b.AgeGroup))
                .reduce((s, r) => s + (r[field] || 0), 0);
        },

        getMtct13Cell(ageLabel, catCode, field) {
            const row = (this.breakdowns || []).find(b =>
                b.ChiSoCode === 'MTCT1.3' && b.AgeGroup === ageLabel && b.CategoryCode === catCode
            );
            return row ? (row[field] || 0) : 0;
        },

        getMtct13ColTotal(catCode, field) {
            const allowed = this.visibleAgeGroups;
            return (this.breakdowns || [])
                .filter(b => b.ChiSoCode === 'MTCT1.3' && b.CategoryCode === catCode && allowed.includes(b.AgeGroup))
                .reduce((s, r) => s + (r[field] || 0), 0);
        },

        getKq31Rows() {
            const code = 'MTCT-KQ3.1_' + (this.viewOptions.kq31Mode || 'LUOT');
            return this.getBreakdownByCode(code);
        },

        getKq32Cell(catCode, field) {
            const code = 'MTCT-KQ3.2_' + (this.viewOptions.kq32Mode || 'LUOT');
            const row = (this.breakdowns || []).find(b => b.ChiSoCode === code && b.CategoryCode === catCode);
            return row ? (row[field] || 0) : 0;
        },

        getKq32RowTotal(field) {
            return this.getKq32Cell('ART', field) + this.getKq32Cell('HEAL', field) + this.getKq32Cell('OTHER', field);
        },

        getKq32ColTotal(catCode) {
            const code = 'MTCT-KQ3.2_' + (this.viewOptions.kq32Mode || 'LUOT');
            const row = (this.breakdowns || []).find(b => b.ChiSoCode === code && b.CategoryCode === catCode);
            return row ? (row.Tong || 0) : 0;
        },

        sumField(list, field) {
            return (list || []).reduce((acc, r) => acc + (r[field] || 0), 0);
        },

        formatInt(val) {
            if (val == null) return '-';
            return Number(val).toLocaleString('vi-VN');
        },

        formatPctOnly(num, den) {
            if (den == null) return '-';
            if (den === 0) return '0.0%';
            return (((num || 0) / den) * 100).toFixed(1) + '%';
        },

        formatRatioOnly(num, den) {
            if (den == null) return '';
            return `(${(num || 0).toLocaleString('vi-VN')}/${den.toLocaleString('vi-VN')})`;
        },

        canClickCell(item, field) {
            if (!item || !item.CanDrillDown || item.RowType === 'SEC') return false;
            const val = item[field];
            return val != null && val > 0;
        },

        handleMainCellClick(item, gc) {
            if (!this.canClickCell(item, gc.field)) return;
            const targetCode = item.RowType === 'PCT' ? (item.Code + '_NUM') : item.Code;
            this.drillCell(targetCode, `${item.Code} - ${item.ChiTieu} (${gc.label})`, {
                gioiTinh: gc.gtId || null
            });
        },

        drillCell(chiTieuCode, title, extra) {
            const opts = extra || {};
            this.drillDown.chiTieuCode = chiTieuCode;
            this.drillDown.title = title;
            this.drillDown.doiTuong = opts.doiTuong || null;
            this.drillDown.gioiTinh = opts.gioiTinh || null;
            this.drillDown.nhomTuoi = opts.nhomTuoi || null;
            this.drillDown.prov6 = opts.prov6 || null;
            this.drillDown.subType = opts.subType || null;
            this.drillDown.searchText = '';
            this.drillDown.items = [];
            this.drillDown.isLoading = true;

            this.openModal('#modalChiSoDrillDown');

            const self = this;
            this.readDateInputsIfCustom();
            $.ajax({
                url: '/BaoCaoChiSoCD45/GetDrillDownData',
                type: 'POST',
                data: {
                    ChiTieuCode: self.drillDown.chiTieuCode,
                    FromDate: self.filters.fromDate,
                    ToDate: self.filters.toDate,
                    MaTinh: self.filters.maTinh,
                    MaNhom: self.filters.maNhom,
                    IsCumulative: self.filters.isCumulative,
                    DoiTuong: self.drillDown.doiTuong,
                    GioiTinh: self.drillDown.gioiTinh,
                    NhomTuoi: self.drillDown.nhomTuoi,
                    Prov6: self.drillDown.prov6,
                    SubType: self.drillDown.subType
                }
            }).done(res => {
                if (res && res.Success) {
                    self.drillDown.items = res.Data || [];
                } else if (typeof toastr !== 'undefined') {
                    toastr.error((res && res.Message) || 'Không tải được dữ liệu chi tiết');
                }
            }).fail(() => {
                if (typeof toastr !== 'undefined') toastr.error('Lỗi kết nối khi tải danh sách chi tiết.');
            }).always(() => {
                self.drillDown.isLoading = false;
            });
        },

        syncDateInputs() {
            const txtFrom = document.getElementById('txtFromDate');
            const txtTo = document.getElementById('txtToDate');
            if (txtFrom) txtFrom.value = this.filters.fromDate || '';
            if (txtTo) txtTo.value = this.filters.toDate || '';
        },

        readDateInputsIfCustom() {
            if (this.filters.periodType === 'TuyChon') {
                const txtFrom = document.getElementById('txtFromDate');
                const txtTo = document.getElementById('txtToDate');
                if (txtFrom) this.filters.fromDate = (txtFrom.value || '').trim();
                if (txtTo) this.filters.toDate = (txtTo.value || '').trim();
            }
        },

        onPeriodChange(autoSearch = true) {
            const y = parseInt(this.filters.nam, 10) || currentYear;
            if (this.filters.periodType === '12T') {
                this.filters.fromDate = `01/01/${y}`;
                this.filters.toDate = `31/12/${y}`;
            } else if (this.filters.periodType === '6T') {
                if (this.filters.halfYear === 'H1') {
                    this.filters.fromDate = `01/01/${y}`;
                    this.filters.toDate = `30/06/${y}`;
                } else {
                    this.filters.fromDate = `01/07/${y}`;
                    this.filters.toDate = `31/12/${y}`;
                }
            } else if (this.filters.periodType === 'ALL') {
                this.filters.fromDate = '';
                this.filters.toDate = '';
            }
            this.syncDateInputs();
            if (autoSearch && this.filters.periodType !== 'TuyChon') {
                this.search();
            }
        },

        onCityChange() {
            if (this.filters.maNhom) {
                const stillValid = this.filteredNhoms.some(n => n.manhom_tbh === this.filters.maNhom);
                if (!stillValid) this.filters.maNhom = '';
            }
        },

        switchCityMode(mode) {
            if (this.filters.cityMode === mode) return;
            this.filters.cityMode = mode;
            this.filters.maTinh = '';
            this.filters.maNhom = '';
            this.loadFilterData();
        },

        loadFilterData() {
            const self = this;
            return $.ajax({
                url: '/BaoCaoChiSoCD45/GetFilterData',
                type: 'POST',
                data: { cityMode: self.filters.cityMode }
            }).done(res => {
                if (res && res.Success) {
                    self.cities = res.Cities || [];
                    self.nhoms = res.Nhoms || [];
                    self.isAdmin = !!res.IsAdmin;
                }
            });
        },

        search() {
            const self = this;
            this.readDateInputsIfCustom();
            this.isLoading = true;
            this.warningMsg = '';

            $.ajax({
                url: '/BaoCaoChiSoCD45/SearchBaoCao',
                type: 'POST',
                data: {
                    FromDate: self.filters.fromDate,
                    ToDate: self.filters.toDate,
                    MaTinh: self.filters.maTinh,
                    MaNhom: self.filters.maNhom,
                    IsCumulative: self.filters.isCumulative,
                    Nam: self.filters.periodType === 'ALL' ? null : self.filters.nam,
                    MaKy: self.filters.periodType
                }
            }).done(res => {
                if (res && res.Success) {
                    self.rows = res.Data || [];
                    self.breakdowns = res.Breakdowns || [];
                    self.warningMsg = res.Warning || '';
                } else {
                    if (typeof toastr !== 'undefined') toastr.error((res && res.Message) || 'Không thể tải báo cáo');
                    else alert((res && res.Message) || 'Không thể tải báo cáo');
                }
            }).fail(() => {
                if (typeof toastr !== 'undefined') toastr.error('Lỗi kết nối máy chủ khi tải báo cáo.');
            }).always(() => {
                self.isLoading = false;
            });
        },

        resetFilters() {
            const defYear = currentYear >= 2025 && currentYear <= 2028 ? currentYear : 2026;
            this.filters.periodType = '12T';
            this.filters.nam = defYear;
            this.filters.halfYear = new Date().getMonth() < 6 ? 'H1' : 'H2';
            this.filters.maTinh = '';
            this.filters.maNhom = '';
            this.filters.isCumulative = true;
            this.mtct12AgeFilter = 'ALL';
            this.onPeriodChange(true);
        },

        exportExcel() {
            this.readDateInputsIfCustom();
            const params = new URLSearchParams({
                FromDate: this.filters.fromDate || '',
                ToDate: this.filters.toDate || '',
                MaTinh: this.filters.maTinh || '',
                MaNhom: this.filters.maNhom || '',
                IsCumulative: this.filters.isCumulative ? 'true' : 'false',
                Nam: this.filters.periodType === 'ALL' ? '' : (this.filters.nam || ''),
                MaKy: this.filters.periodType || '12T',
                IncludeSubRows: 'false',
                IncludeMetaCols: this.viewOptions.showMetaCols ? 'true' : 'false',
                PortalOrder: this.viewOptions.portalOrder ? 'true' : 'false',
                IncludeNA: this.viewOptions.showNA ? 'true' : 'false'
            });
            window.location.href = '/BaoCaoChiSoCD45/ExportExcel?' + params.toString();
        },

        exportDrillDownExcel() {
            this.readDateInputsIfCustom();
            const params = new URLSearchParams({
                ChiTieuCode: this.drillDown.chiTieuCode || '',
                FromDate: this.filters.fromDate || '',
                ToDate: this.filters.toDate || '',
                MaTinh: this.filters.maTinh || '',
                MaNhom: this.filters.maNhom || '',
                IsCumulative: this.filters.isCumulative ? 'true' : 'false',
                DoiTuong: this.drillDown.doiTuong != null ? this.drillDown.doiTuong : '',
                GioiTinh: this.drillDown.gioiTinh != null ? this.drillDown.gioiTinh : '',
                NhomTuoi: this.drillDown.nhomTuoi != null ? this.drillDown.nhomTuoi : '',
                Prov6: this.drillDown.prov6 || '',
                SubType: this.drillDown.subType || ''
            });
            window.location.href = '/BaoCaoChiSoCD45/ExportDrillDownExcel?' + params.toString();
        },

        openConfigModal() {
            this.configModal.nam = this.filters.nam || 2026;
            this.configModal.maKy = (this.filters.periodType === 'TuyChon' ? '12T' : this.filters.periodType) || '12T';
            this.openModal('#modalChiSoConfig');
            this.loadConfig();
        },

        getCfgVal(paramCode) {
            const it = (this.configModal.items || []).find(c => c.MA_THAM_SO === paramCode);
            return it && it.GIA_TRI != null ? Number(it.GIA_TRI) : 0;
        },

        setCfgVal(paramCode, rawVal) {
            const it = (this.configModal.items || []).find(c => c.MA_THAM_SO === paramCode);
            const num = Math.max(0, parseInt(rawVal, 10) || 0);
            if (it) it.GIA_TRI = num;
        },

        sumCfgProv(gtSuffix) {
            return this.projectProvinces.reduce((s, p) => s + this.getCfgVal(`CFG_KQ1_3_${p.code}_${gtSuffix}`), 0);
        },

        loadConfig() {
            const self = this;
            this.configModal.isLoading = true;
            $.ajax({
                url: '/BaoCaoChiSoCD45/GetConfig',
                type: 'POST',
                data: { Nam: self.configModal.nam, MaKy: self.configModal.maKy }
            }).done(res => {
                if (res && res.Success) {
                    self.configModal.items = res.Data || [];
                } else if (typeof toastr !== 'undefined') {
                    toastr.error((res && res.Message) || 'Không tải được cấu hình');
                }
            }).always(() => {
                self.configModal.isLoading = false;
            });
        },

        saveConfig() {
            const self = this;
            this.configModal.isSaving = true;
            $.ajax({
                url: '/BaoCaoChiSoCD45/SaveConfig',
                type: 'POST',
                contentType: 'application/json; charset=utf-8',
                data: JSON.stringify({
                    Nam: self.configModal.nam,
                    MaKy: self.configModal.maKy,
                    Items: self.configModal.items
                })
            }).done(res => {
                if (res && res.Success) {
                    if (typeof toastr !== 'undefined') toastr.success(res.Message || 'Đã lưu cấu hình!');
                    self.closeModal('#modalChiSoConfig');
                    self.search();
                } else if (typeof toastr !== 'undefined') {
                    toastr.error((res && res.Message) || 'Lưu cấu hình thất bại');
                }
            }).fail(() => {
                if (typeof toastr !== 'undefined') toastr.error('Lỗi kết nối khi lưu cấu hình.');
            }).always(() => {
                self.configModal.isSaving = false;
            });
        },

        openModal(selector) {
            if (window.bootstrap && window.bootstrap.Modal) {
                const el = document.querySelector(selector);
                if (el) {
                    window.bootstrap.Modal.getOrCreateInstance(el).show();
                    return;
                }
            }
            if (window.$ && $.fn.modal) {
                $(selector).modal('show');
            }
        },

        closeModal(selector) {
            if (window.bootstrap && window.bootstrap.Modal) {
                const el = document.querySelector(selector);
                if (el) {
                    const inst = window.bootstrap.Modal.getInstance(el);
                    if (inst) { inst.hide(); return; }
                }
            }
            if (window.$ && $.fn.modal) {
                $(selector).modal('hide');
            }
        }
    };
}
