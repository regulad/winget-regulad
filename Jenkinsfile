// Rebuilds the source on each release of a package it carries: Jenkins
// (ci.regulad.xyz) runs this when one of packages.jsonc's repositories
// publishes a release, and it starts build.yml on master through
// workflow_dispatch (AGENTS.md, "Rebuilding on a release").
//
// Each of those repositories has a `release` webhook, which regulad/homelab
// manages, delivering to Jenkins's Generic Webhook Trigger with this job's
// token, `winget-regulad`. Jenkins checks each delivery's signature
// (X-Hub-Signature-256) before any job sees it. The `regulad` organization
// folder builds this file for every branch and pull request too, and on each
// push, so:
// - the trigger is registered on master alone, since the plugin starts every
//   job whose trigger carries the token;
// - it keeps only `release` deliveries whose action is `released`, which
//   GitHub sends when a release goes out, or a pre-release becomes one, and
//   never for a pre-release;
// - it dispatches only when the trigger started the build: a push's build does
//   nothing, as build.yml runs on the push itself;
// - it dispatches with `regulad-jenkins-winget-regulad`, a token of the
//   regulad-jenkins App for this repository alone, not the folder's own
//   `regulad-jenkins`, which reaches every repository.
// Scripted rather than declarative, since the trigger depends on the branch.
properties([
  buildDiscarder(logRotator(numToKeepStr: '100')),
  disableConcurrentBuilds(),
  pipelineTriggers(env.BRANCH_NAME == 'master' ? [
    GenericTrigger(
      genericVariables: [
        [key: 'ACTION', value: '$.action'],
        [key: 'REPOSITORY', value: '$.repository.full_name'],
        [key: 'TAG', value: '$.release.tag_name']
      ],
      // The plugin names it x_github_event.
      genericHeaderVariables: [[key: 'X-GitHub-Event', regexpFilter: '']],
      token: 'winget-regulad',
      causeString: '$REPOSITORY released $TAG',
      printContributedVariables: true,
      printPostContent: false,
      regexpFilterText: '$x_github_event $ACTION',
      regexpFilterExpression: '^release released$'
    )
  ] : [])
])

if (currentBuild.getBuildCauses('org.jenkinsci.plugins.gwt.GenericCause')) {
  node('podman') {
    timeout(time: 10, unit: 'MINUTES') {
      withCredentials([usernamePassword(credentialsId: 'regulad-jenkins-winget-regulad',
                                        usernameVariable: 'GITHUB_APP', passwordVariable: 'GITHUB_TOKEN')]) {
        sh '''
          curl -fsS -X POST -H "Authorization: Bearer $GITHUB_TOKEN" \
            -H 'Accept: application/vnd.github+json' -H 'X-GitHub-Api-Version: 2022-11-28' \
            -d '{"ref":"master"}' \
            https://api.github.com/repos/regulad/winget-regulad/actions/workflows/build.yml/dispatches
        '''
      }
    }
  }
}
