// Copyright 2026 ImmersiveFusion
// SPDX-License-Identifier: Apache-2.0

package submodule

import (
	"reflect"
	"strings"
	"testing"
)

const goodGitmodules = `[submodule "third_party/opentelemetry-proto"]
	path = third_party/opentelemetry-proto
	url = https://github.com/open-telemetry/opentelemetry-proto.git
	branch = v1.11.1
`

func TestGitmodulesGood(t *testing.T) {
	e, err := ParseGitmodules(goodGitmodules)
	if err != nil {
		t.Fatal(err)
	}
	if err := CheckGitmodules(e); err != nil {
		t.Fatal(err)
	}
}

func TestGitmodulesCRLF(t *testing.T) {
	e, err := ParseGitmodules(strings.ReplaceAll(goodGitmodules, "\n", "\r\n"))
	if err != nil {
		t.Fatal(err)
	}
	if err := CheckGitmodules(e); err != nil {
		t.Fatal(err)
	}
}

func TestGitmodulesRefusals(t *testing.T) {
	cases := map[string]string{
		"lookalike URL": strings.Replace(goodGitmodules, "open-telemetry/opentelemetry-proto.git", "open-telemetry/opentelemetry-proto-fork.git", 1),
		"no .git":       strings.Replace(goodGitmodules, "opentelemetry-proto.git", "opentelemetry-proto", 1),
		"http":          strings.Replace(goodGitmodules, "https://", "http://", 1),
		"other path":    strings.Replace(goodGitmodules, "path = third_party/opentelemetry-proto", "path = vendor/otel", 1),
		"two submodules": goodGitmodules + `[submodule "x"]
	path = x
	url = https://example.com/x.git
`,
		"none":        "",
		"no branch":   strings.Replace(goodGitmodules, "\tbranch = v1.11.1\n", "", 1),
		"branch main": strings.Replace(goodGitmodules, "v1.11.1", "main", 1),
		"branch no v": strings.Replace(goodGitmodules, "v1.11.1", "1.11.1", 1),
	}
	for name, text := range cases {
		e, err := ParseGitmodules(text)
		if err != nil {
			t.Fatalf("%s: parse: %v", name, err)
		}
		if CheckGitmodules(e) == nil {
			t.Errorf("%s: want a refusal", name)
		}
	}
}

func TestGitmodulesParseRefusals(t *testing.T) {
	cases := map[string]string{
		"update command": goodGitmodules + "\tupdate = !sh -c evil\n",
		"other section":  "[core]\n\tbare = true\n",
		"no section":     "path = x\n",
		"no equals":      "[submodule \"x\"]\n\tpath\n",
	}
	for name, text := range cases {
		if _, err := ParseGitmodules(text); err == nil {
			t.Errorf("%s: want a parse error", name)
		}
	}
}

const sha = "b3f75588eb23c5fca62264edd05d382de49beb1a"

func TestParseLsTree(t *testing.T) {
	got, err := ParseLsTree("160000 commit "+sha+"\tthird_party/opentelemetry-proto\n", WantPath)
	if err != nil || got != sha {
		t.Fatalf("got %q, %v", got, err)
	}
	if _, err := ParseLsTree("100644 blob "+sha+"\tthird_party/opentelemetry-proto\n", WantPath); err == nil {
		t.Fatal("a blob is not a gitlink")
	}
	if _, err := ParseLsTree("", WantPath); err == nil {
		t.Fatal("want an error for a missing path")
	}
}

func TestReleaseTagsFor(t *testing.T) {
	ls := strings.Join([]string{
		"1111111111111111111111111111111111111111\trefs/tags/v1.11.1",
		sha + "\trefs/tags/v1.11.1^{}",
		sha + "\trefs/tags/v1.11.1-rc.1",
		sha + "\trefs/tags/main-snapshot",
		"2222222222222222222222222222222222222222\trefs/tags/v1.12.0",
		"3333333333333333333333333333333333333333\trefs/tags/v1.12.0^{}",
	}, "\n")
	if got := ReleaseTagsFor(ls, sha); !reflect.DeepEqual(got, []string{"v1.11.1"}) {
		t.Fatalf("got %v", got)
	}
	// The annotated tag object's own SHA is not a commit and must not match.
	if got := ReleaseTagsFor(ls, "1111111111111111111111111111111111111111"); len(got) != 0 {
		t.Fatalf("tag object SHA matched: %v", got)
	}
	// A lightweight release tag matches on its plain line.
	if got := ReleaseTagsFor("4444444444444444444444444444444444444444\trefs/tags/v2.0.0", "4444444444444444444444444444444444444444"); !reflect.DeepEqual(got, []string{"v2.0.0"}) {
		t.Fatalf("lightweight: got %v", got)
	}
	// A commit that only a pre-release tag names is not a release.
	if got := ReleaseTagsFor(sha+"\trefs/tags/v1.13.0-rc.1", sha); len(got) != 0 {
		t.Fatalf("pre-release matched: %v", got)
	}
}
