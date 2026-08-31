# PC Bridge Store package

`AppxManifest.template.xml`에는 Partner Center가 발급한 identity를 저장하지 않는다. 제출 후보는 다음 값을 빌드 시 주입한다.

- `PackageName`: Partner Center의 Package/Identity/Name
- `Publisher`: Partner Center의 Package/Identity/Publisher
- `PublisherDisplayName`: Store에 표시할 게시자 이름

개발 기본값은 로컬 MakeAppx·WACK 확인용이며 Store 제출용으로 사용할 수 없다. v1.0은 `runFullTrust`와 인터넷 클라이언트만 선언하며 Share Target과 Explorer 확장은 포함하지 않는다.
