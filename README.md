# AFM Software Suite

이 저장소는 두 개의 독립 Windows 데스크톱 프로그램으로 구성됨.

- `DB_Editor/`: AFM 기준 데이터 및 가격 DB 관리 프로그램
- `AFM_Specification_Generator/`: 고객 사양 협의 및 XLSX/PDF 문서 생성 프로그램

각 프로그램은 독립된 .NET 프로젝트 파일(`.csproj`)을 보유하며, 서로 다른 실행 파일로 빌드함. 두 프로그램의 소스는 각자의 최상위 폴더 안에서만 관리함.

기준 DB는 DB Editor에서 관리하고, Specification Generator는 해당 DB를 읽기 전용으로 연결함.
