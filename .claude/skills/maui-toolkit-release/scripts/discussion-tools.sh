#!/usr/bin/env bash
# GraphQL helpers for release Discussions. Bodies come from files, so quoting never mangles markdown.
# Usage: discussion-tools.sh <command> <args...>
#   discussion_id <owner/repo> <number>          print the discussion's node id (D_...)
#   update_discussion <D_id> <body file>         set a discussion body (after "gh release edit", so both match)
#   add_comment <D_id> <body file>               add a top-level comment, print its URL
#   add_reply <D_id> <comment id> <body file>    add a reply to a comment (replyToId), print its URL
#   update_comment <DC_id> <body file>           edit a comment
#   delete_comment <DC_id>                       delete a comment
# Posting commands change GitHub: run them only after the maintainer's go-ahead.
# Comment node ids (DC_...) come from the add_* output URL via: gh api graphql with discussion comments, or the REST node_id.
set -e

discussion_id() {
  local owner=${1%%/*} name=${1#*/}
  gh api graphql -F owner="$owner" -F name="$name" -F number="$2" \
    -f query='query($owner:String!,$name:String!,$number:Int!){repository(owner:$owner,name:$name){discussion(number:$number){id}}}' \
    --jq .data.repository.discussion.id
}
update_discussion() {
  gh api graphql -F id="$1" -F body=@"$2" \
    -f query='mutation($id:ID!,$body:String!){updateDiscussion(input:{discussionId:$id,body:$body}){discussion{url body}}}' \
    --jq '"discussion bodylen=\(.data.updateDiscussion.discussion.body|length)"'
}
add_comment() {
  gh api graphql -F d="$1" -F body=@"$2" \
    -f query='mutation($d:ID!,$body:String!){addDiscussionComment(input:{discussionId:$d,body:$body}){comment{url id}}}' \
    --jq '.data.addDiscussionComment.comment | "\(.url) \(.id)"'
}
add_reply() {
  gh api graphql -F d="$1" -F r="$2" -F body=@"$3" \
    -f query='mutation($d:ID!,$r:ID!,$body:String!){addDiscussionComment(input:{discussionId:$d,replyToId:$r,body:$body}){comment{url id}}}' \
    --jq '.data.addDiscussionComment.comment | "\(.url) \(.id)"'
}
update_comment() {
  gh api graphql -F id="$1" -F body=@"$2" \
    -f query='mutation($id:ID!,$body:String!){updateDiscussionComment(input:{commentId:$id,body:$body}){comment{url}}}' \
    --jq .data.updateDiscussionComment.comment.url
}
delete_comment() {
  gh api graphql -F id="$1" \
    -f query='mutation($id:ID!){deleteDiscussionComment(input:{id:$id}){comment{id}}}' \
    --jq '"deleted \(.data.deleteDiscussionComment.comment.id)"'
}

# Run as a command, or source it to get the functions.
if [ "${BASH_SOURCE[0]}" = "$0" ]; then
  cmd=${1:-}
  case "$cmd" in
    discussion_id|update_discussion|add_comment|add_reply|update_comment|delete_comment) shift; "$cmd" "$@" ;;
    *) sed -n '2,12p' "$0" >&2; exit 2 ;;
  esac
fi
