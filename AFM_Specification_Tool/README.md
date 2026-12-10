# AFM Specification Tool

AFM 고객 사양 협의 및 최종 문서 생성용 Windows 데스크톱 프로그램.

## 구성
- .NET 8 WPF / ModernWpf
- 기존 PriceList_DB_Editor의 SQLite DB를 읽기 전용으로 연결
- 고객별 사양 선택 및 프로젝트 JSON 저장
- XLSX 출력: ClosedXML
- PDF 출력: QuestPDF

## 실행
1. Visual Studio 2022 또는 .NET 8 SDK가 설치된 Windows 환경에서 프로젝트를 엶.
2. NuGet 패키지를 복원함.
3. 실행 후 '기준 DB 연결'에서 기존 프로그램의 pricelist.db를 선택함.
4. 제품 그룹과 장비를 선택하고 고객 요구 사양의 선택란 및 수량을 입력함.
5. 프로젝트를 저장하거나 XLSX/PDF를 출력함.

## 데이터 안전
기준 DB는 SQLite ReadOnly 모드로 연결함. 신규 프로그램에서 원본 DB를 수정하지 않음.
고객별 프로젝트는 별도 JSON 파일로 저장함.

## 초기 버전 범위
현재 버전은 그룹/장비/부품 목록 조회, 사양 선택, 수량 지정, 협의 메모, 프로젝트 저장/열기, XLSX/PDF 출력을 제공함.
선택 코드의 필수/선택/대체 가능 여부에 대한 정식 규칙 및 가격 산정 로직은 업무 규칙 확인 후 추가해야 함.
